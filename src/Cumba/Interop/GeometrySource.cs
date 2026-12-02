using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Cumba.Core.Welcome;
using Microsoft.UI.Composition;

namespace Cumba.Interop;

/// <summary>
/// A curved path for the compositor without Win2D: a Direct2D path geometry offered through
/// Windows' documented IGeometrySource2D and IGeometrySource2DInterop, which CompositionPath
/// takes. The source is a small native object; the compositor asks it for the geometry,
/// built with Cumba's Direct2D factory or with its own.
/// </summary>
internal static unsafe class GeometrySource
{
    private const int Ok = 0;
    private const int NoInterface = unchecked((int)0x80004002);
    private const int Fail = unchecked((int)0x80004005);
    private const int MultiThreaded = 1;
    private const int FigureBeginHollow = 1;
    private const int FigureEndOpen = 0;

    private static readonly Guid IidUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IidInspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
    private static readonly Guid IidAgile = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");
    private static readonly Guid IidSource = new("CAFF7902-670C-4181-A624-DA977203B845");
    private static readonly Guid IidInterop = new("0657AF73-53FD-47CF-84FF-C8492D2A80A3");
    private static readonly Guid IidFactory = new("06152247-6F50-465A-9245-118BFD3B6007");

    private static readonly void** SourceVtable = MakeSourceVtable();
    private static readonly void** InteropVtable = MakeInteropVtable();
    private static readonly Lazy<IntPtr> Factory = new(CreateFactory);

    /// <summary>The native object: two interface pointers, then its own state.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Source
    {
        public void** SourceTable;
        public void** InteropTable;
        public int References;
        public IntPtr Geometry;
        public IntPtr Curves;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point(float x, float y)
    {
        public float X = x;
        public float Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bezier
    {
        public Point C1;
        public Point C2;
        public Point To;
    }

    [DllImport("d2d1.dll", ExactSpelling = true)]
    private static extern int D2D1CreateFactory(int factoryType, in Guid riid, IntPtr options, out IntPtr factory);

    /// <summary>One open stroke through the curves, for a CompositionPathGeometry.</summary>
    public static CompositionPath Path(IReadOnlyList<HelloCurve> curves)
    {
        var copy = curves.ToArray();
        if (copy.Length == 0 || Factory.Value == IntPtr.Zero)
        {
            throw new InvalidOperationException("no path");
        }
        var hr = Build(Factory.Value, copy, out var geometry);
        Marshal.ThrowExceptionForHR(hr);
        var source = (Source*)NativeMemory.AllocZeroed((nuint)sizeof(Source));
        source->SourceTable = SourceVtable;
        source->InteropTable = InteropVtable;
        source->References = 1;
        source->Geometry = geometry;
        source->Curves = GCHandle.ToIntPtr(GCHandle.Alloc(copy));
        try
        {
            var projected = WinRT.MarshalInterface<Windows.Graphics.IGeometrySource2D>.FromAbi((IntPtr)source);
            return new CompositionPath(projected);
        }
        finally
        {
            Release(source);
        }
    }

    private static IntPtr CreateFactory()
    {
        var hr = D2D1CreateFactory(MultiThreaded, IidFactory, IntPtr.Zero, out var factory);
        return hr < 0 ? IntPtr.Zero : factory;
    }

    private static void** Table(IntPtr com) => *(void***)com;

    private static void ReleaseCom(IntPtr com) => ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Table(com)[2])(com);

    /// <summary>An ID2D1PathGeometry (an ID2D1Geometry) made with this factory.</summary>
    private static int Build(IntPtr factory, HelloCurve[] curves, out IntPtr geometry)
    {
        geometry = IntPtr.Zero;
        IntPtr path;
        // ID2D1Factory::CreatePathGeometry
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Table(factory)[10])(factory, &path);
        if (hr < 0)
        {
            return hr;
        }
        IntPtr sink;
        // ID2D1PathGeometry::Open
        hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Table(path)[17])(path, &sink);
        if (hr < 0)
        {
            ReleaseCom(path);
            return hr;
        }
        var segments = new Bezier[curves.Length];
        for (var i = 0; i < curves.Length; i++)
        {
            var c = curves[i];
            segments[i] = new Bezier { C1 = new(c.C1.X, c.C1.Y), C2 = new(c.C2.X, c.C2.Y), To = new(c.To.X, c.To.Y) };
        }
        var table = Table(sink);
        // ID2D1GeometrySink: BeginFigure, AddBeziers, EndFigure, Close.
        ((delegate* unmanaged[Stdcall]<IntPtr, Point, int, void>)table[5])(sink, new Point(curves[0].From.X, curves[0].From.Y), FigureBeginHollow);
        fixed (Bezier* first = segments)
        {
            ((delegate* unmanaged[Stdcall]<IntPtr, Bezier*, uint, void>)table[7])(sink, first, (uint)segments.Length);
        }
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)table[8])(sink, FigureEndOpen);
        hr = ((delegate* unmanaged[Stdcall]<IntPtr, int>)table[9])(sink);
        ReleaseCom(sink);
        if (hr < 0)
        {
            ReleaseCom(path);
            return hr;
        }
        geometry = path;
        return Ok;
    }

    private static void** MakeSourceVtable()
    {
        var table = (void**)NativeMemory.Alloc((nuint)(6 * sizeof(void*)));
        table[0] = (delegate* unmanaged[Stdcall]<Source*, Guid*, void**, int>)&QueryInterface;
        table[1] = (delegate* unmanaged[Stdcall]<Source*, uint>)&AddRef;
        table[2] = (delegate* unmanaged[Stdcall]<Source*, uint>)&ReleaseSource;
        table[3] = (delegate* unmanaged[Stdcall]<Source*, uint*, Guid**, int>)&GetIids;
        table[4] = (delegate* unmanaged[Stdcall]<Source*, IntPtr*, int>)&GetRuntimeClassName;
        table[5] = (delegate* unmanaged[Stdcall]<Source*, int*, int>)&GetTrustLevel;
        return table;
    }

    private static void** MakeInteropVtable()
    {
        var table = (void**)NativeMemory.Alloc((nuint)(5 * sizeof(void*)));
        table[0] = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, void**, int>)&InteropQueryInterface;
        table[1] = (delegate* unmanaged[Stdcall]<IntPtr, uint>)&InteropAddRef;
        table[2] = (delegate* unmanaged[Stdcall]<IntPtr, uint>)&InteropRelease;
        table[3] = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)&GetGeometry;
        table[4] = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)&TryGetGeometryUsingFactory;
        return table;
    }

    /// <summary>The object behind its second interface pointer.</summary>
    private static Source* FromInterop(IntPtr self) => (Source*)((byte*)self - sizeof(void*));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int QueryInterface(Source* self, Guid* iid, void** result)
    {
        var id = *iid;
        if (id == IidUnknown || id == IidInspectable || id == IidSource || id == IidAgile)
        {
            *result = self;
        }
        else if (id == IidInterop)
        {
            *result = &self->InteropTable;
        }
        else
        {
            *result = null;
            return NoInterface;
        }
        Interlocked.Increment(ref self->References);
        return Ok;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint AddRef(Source* self) => (uint)Interlocked.Increment(ref self->References);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint ReleaseSource(Source* self) => Release(self);

    private static uint Release(Source* self)
    {
        var left = Interlocked.Decrement(ref self->References);
        if (left == 0)
        {
            ReleaseCom(self->Geometry);
            GCHandle.FromIntPtr(self->Curves).Free();
            NativeMemory.Free(self);
        }
        return (uint)left;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetIids(Source* self, uint* count, Guid** iids)
    {
        *count = 0;
        *iids = null;
        return Ok;
    }

    /// <summary>No class name: the caller takes it as the interface it asked for.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetRuntimeClassName(Source* self, IntPtr* name)
    {
        *name = IntPtr.Zero;
        return Ok;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetTrustLevel(Source* self, int* level)
    {
        *level = 0;
        return Ok;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int InteropQueryInterface(IntPtr self, Guid* iid, void** result)
    {
        var source = FromInterop(self);
        var id = *iid;
        if (id == IidInterop)
        {
            *result = (void*)self;
        }
        else if (id == IidUnknown || id == IidInspectable || id == IidSource || id == IidAgile)
        {
            *result = source;
        }
        else
        {
            *result = null;
            return NoInterface;
        }
        Interlocked.Increment(ref source->References);
        return Ok;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint InteropAddRef(IntPtr self) => (uint)Interlocked.Increment(ref FromInterop(self)->References);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint InteropRelease(IntPtr self) => Release(FromInterop(self));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetGeometry(IntPtr self, IntPtr* geometry)
    {
        var source = FromInterop(self);
        var com = source->Geometry;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Table(com)[1])(com);
        *geometry = com;
        return Ok;
    }

    /// <summary>The same path made with the compositor's own factory.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int TryGetGeometryUsingFactory(IntPtr self, IntPtr factory, IntPtr* geometry)
    {
        *geometry = IntPtr.Zero;
        try
        {
            if (factory == IntPtr.Zero || GCHandle.FromIntPtr(FromInterop(self)->Curves).Target is not HelloCurve[] curves)
            {
                return Fail;
            }
            var hr = Build(factory, curves, out var built);
            *geometry = built;
            return hr;
        }
        catch (Exception)
        {
            return Fail;
        }
    }
}
