using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace Cumba.Agents;

/// <summary>
/// <c>Cumba.exe --status-line [--then &lt;Base64&gt;]</c>, Claude Code's status line once the
/// bridge is installed (see <see cref="Core.Agents.StatusLine"/>). Like the hook, it opens no
/// window and loads no WinUI: it reads the input, hands it to the running Cumba, runs the
/// user's previous command with the same input in the shell that ran it (Git Bash or
/// PowerShell, as Claude Code chose) and prints that command's output as it is. It always
/// exits with 0; when Cumba isn't running, only the user's own status line runs.
/// </summary>
internal static class StatusLineClient
{
    private const string RunningMutex = @"Local\LJASP.Cumba";

    public static int Run(string[] args)
    {
        try
        {
            var previous = args is [_, "--then", var encoded, ..] ? Decode(encoded) : null;
            using var stdin = Console.OpenStandardInput();
            using var buffer = new MemoryStream();
            stdin.CopyTo(buffer);
            var input = buffer.ToArray();
            var sending = Task.Run(() => Send(input));
            if (previous is not null)
            {
                RunPrevious(previous, input);
            }
            sending.Wait(TimeSpan.FromSeconds(1));
        }
        catch (Exception)
        {
            // The status line must never fail because of Cumba.
        }
        return 0;
    }

    private static string? Decode(string encoded)
    {
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static void Send(byte[] input)
    {
        try
        {
            if (input.Length == 0 || input.Length > HookPipe.MaxBody || !Mutex.TryOpenExisting(RunningMutex, out var running))
            {
                return;
            }
            running.Dispose();
            using var pipe = new NamedPipeClientStream(".", HookPipe.Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            pipe.Connect(300);
            var header = new JsonObject { ["v"] = 1, ["agent"] = "claude", ["kind"] = "status" };
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            HookPipe.WriteFrameAsync(pipe, HookPipe.Utf8.GetBytes(header.ToJsonString()), cancel.Token).GetAwaiter().GetResult();
            HookPipe.WriteFrameAsync(pipe, input, cancel.Token).GetAwaiter().GetResult();
            HookPipe.ReadFrameAsync(pipe, 16, cancel.Token).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // Cumba is busy or closed; the status line goes on.
        }
    }

    /// <summary>Runs the user's command as the shell that started Cumba would, and passes its output through.</summary>
    private static void RunPrevious(string command, byte[] input)
    {
        var info = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        var shell = ParentShell();
        var name = shell is null ? "" : Path.GetFileNameWithoutExtension(shell).ToLowerInvariant();
        // The command is always quoted, so Git Bash's runtime doesn't expand ~ or * in it
        // before bash itself reads it.
        if (name is "bash" or "sh")
        {
            info.FileName = shell!;
            info.Arguments = "-c " + Quoted(command);
        }
        else if (name is "cmd")
        {
            info.FileName = shell!;
            info.Arguments = "/d /s /c \"" + command + "\"";
        }
        else
        {
            // Claude Code runs the status line in Git Bash or else in PowerShell. Bash waits for
            // Cumba; PowerShell doesn't wait for a windowed program and has usually exited by now,
            // leaving its output and input with Cumba. So a parent that's gone was PowerShell.
            info.FileName = name is "powershell" or "pwsh" ? shell! : Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            info.Arguments = "-NoProfile -NonInteractive -Command " + Quoted(command);
        }
        using var process = Process.Start(info);
        if (process is null)
        {
            return;
        }
        using var output = Console.OpenStandardOutput();
        var copying = process.StandardOutput.BaseStream.CopyToAsync(output);
        try
        {
            process.StandardInput.BaseStream.Write(input);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The command didn't read its input.
        }
        process.WaitForExit();
        copying.Wait(TimeSpan.FromSeconds(1));
        output.Flush();
    }

    /// <summary>One argument in double quotes, escaped the way Windows programs split their command line.</summary>
    internal static string Quoted(string argument)
    {
        var text = new StringBuilder("\"");
        var slashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                slashes++;
                continue;
            }
            text.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
            slashes = 0;
            text.Append(c);
        }
        text.Append('\\', slashes * 2).Append('"');
        return text.ToString();
    }

    /// <summary>The full path of the process that started this one, while it's still running.</summary>
    private static string? ParentShell()
    {
        var processes = HookOrigin.Processes();
        if (!processes.TryGetValue((uint)Environment.ProcessId, out var self))
        {
            return null;
        }
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, self.Parent);
        if (handle == 0)
        {
            return null;
        }
        try
        {
            var path = new StringBuilder(1024);
            var length = path.Capacity;
            return QueryFullProcessImageNameW(handle, 0, path, ref length) ? path.ToString() : null;
        }
        finally
        {
            HookNative.CloseHandle(handle);
        }
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder path, ref int length);
}
