using System.Diagnostics;
using System.Runtime.InteropServices;
using Cumba.Core.Agents;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Agents;

/// <summary>
/// Selects a session's tab in Windows Terminal, as the Mac app does in Terminal and iTerm2.
/// It goes through UI Automation, the documented way to work another app's controls: the
/// tabs are TabItems named after their titles, Claude Code puts the session's title in its
/// tab's, and the one tab that holds it is selected. Off the UI thread; when anything fails
/// the window has still come forward, only on the tab it was on.
/// </summary>
internal static class TerminalTabSelector
{
    private const int ControlTypeProperty = 30003;
    private const int TabItemControlType = 50019;
    private const int SelectionItemPattern = 10010;
    private const int TreeScopeDescendants = 4;

    /// <summary>True when the window is Windows Terminal's (or its Preview's).</summary>
    public static bool Handles(nint window)
    {
        var process = AgentsNative.WindowProcess(window);
        if (process == 0)
        {
            return false;
        }
        try
        {
            using var owner = Process.GetProcessById((int)process);
            return owner.ProcessName.StartsWith("WindowsTerminal", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void Select(nint window, string title) => Task.Run(() =>
    {
        try
        {
            var automation = (IUIAutomation)new CUIAutomation();
            var condition = automation.CreatePropertyCondition(ControlTypeProperty, TabItemControlType);
            var tabs = automation.ElementFromHandle(window).FindAll(TreeScopeDescendants, condition);
            var elements = Enumerable.Range(0, tabs.Length).Select(tabs.GetElement).ToList();
            var index = TerminalTabs.Pick(elements.Select(e => (string?)e.CurrentName()).ToList(), title);
            if (index >= 0 && elements[index].GetCurrentPattern(SelectionItemPattern) is IUIAutomationSelectionItemPattern tab)
            {
                tab.Select();
            }
            Log.Write($"terminal tabs {elements.Count}, session's tab {index}");
        }
        catch (Exception e)
        {
            Log.Write($"terminal tab not selected: {e.GetType().Name}");
        }
    });
}

[ComImport, Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E")]
internal class CUIAutomation;

/// <summary>The few IUIAutomation calls Cumba makes; the rest only hold their places in the vtable.</summary>
[ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomation
{
    void CompareElements();
    void CompareRuntimeIds();
    void GetRootElement();
    IUIAutomationElement ElementFromHandle(nint hwnd);
    void ElementFromPoint();
    void GetFocusedElement();
    void GetRootElementBuildCache();
    void ElementFromHandleBuildCache();
    void ElementFromPointBuildCache();
    void GetFocusedElementBuildCache();
    void CreateTreeWalker();
    void ControlViewWalker();
    void ContentViewWalker();
    void RawViewWalker();
    void RawViewCondition();
    void ControlViewCondition();
    void ContentViewCondition();
    void CreateCacheRequest();
    void CreateTrueCondition();
    void CreateFalseCondition();
    IUIAutomationCondition CreatePropertyCondition(int propertyId, [MarshalAs(UnmanagedType.Struct)] object value);
}

[ComImport, Guid("352FFBA8-0973-437C-A61F-F64CAFD81DF9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationCondition;

[ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationElement
{
    void SetFocus();
    void GetRuntimeId();
    void FindFirst();
    IUIAutomationElementArray FindAll(int scope, IUIAutomationCondition condition);
    void FindFirstBuildCache();
    void FindAllBuildCache();
    void BuildUpdatedCache();
    void GetCurrentPropertyValue();
    void GetCurrentPropertyValueEx();
    void GetCachedPropertyValue();
    void GetCachedPropertyValueEx();
    void GetCurrentPatternAs();
    void GetCachedPatternAs();
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object? GetCurrentPattern(int patternId);
    void GetCachedPattern();
    void GetCachedParent();
    void GetCachedChildren();
    void CurrentProcessId();
    void CurrentControlType();
    void CurrentLocalizedControlType();
    [return: MarshalAs(UnmanagedType.BStr)]
    string CurrentName();
}

[ComImport, Guid("14314595-B4BC-4055-95F2-58F2E42C9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationElementArray
{
    int Length { get; }
    IUIAutomationElement GetElement(int index);
}

[ComImport, Guid("A8EFA66A-0FDA-421A-9194-38021F3578EA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationSelectionItemPattern
{
    void Select();
}
