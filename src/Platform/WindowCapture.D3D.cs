using System;
using System.Runtime.InteropServices;
using Windows.Graphics.DirectX.Direct3D11;

namespace Glint
{
    sealed partial class WindowCapture
    {
        IDevice gpu;
        IContext context;
        IntPtr staging;
        static readonly Guid TextureId = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D

        static T Wrap<T>(IntPtr p)
        {
            try { return (T)Marshal.GetObjectForIUnknown(p); }
            finally { Marshal.Release(p); }
        }

        IDirect3DDevice CreateDevice()
        {
            // BGRA, hardware first and WARP for machines without a compatible GPU.
            int Create(int driver) => D3D11CreateDevice(IntPtr.Zero, driver, IntPtr.Zero, 0x20, IntPtr.Zero,
                0, 7, out gpu, IntPtr.Zero, out context);
            if (Create(1) < 0) Marshal.ThrowExceptionForHR(Create(5));
            CreateDirect3D11DeviceFromDXGIDevice((IDxgiDevice)gpu, out var raw);
            return Wrap<IDirect3DDevice>(raw);
        }

        void CopyTexture(IDirect3DSurface surface)
        {
            if (staging == IntPtr.Zero)
            {
                var desc = new Texture {
                    Width = size.Width, Height = size.Height, Mips = 1, ArraySize = 1, Samples = 1,
                    Format = (int)Format, Usage = 3, CpuAccess = 0x20000 // STAGING, READ
                };
                gpu.CreateTexture2D(ref desc, IntPtr.Zero, out staging);
            }
            var id = TextureId;
            ((ISurfaceAccess)surface).GetInterface(ref id, out var texture);
            try { context.CopyResource(staging, texture); }
            finally { Marshal.Release(texture); }
        }

        Mapped MapFrame()
        {
            // Finish this copy now. Deferring a busy texture to the next tick halves the frame rate.
            Marshal.ThrowExceptionForHR(context.Map(staging, 0, 1, 0, out var data)); // D3D11_MAP_READ
            return data;
        }

        void ReleaseStaging()
        {
            if (staging != IntPtr.Zero) Marshal.Release(staging);
            staging = IntPtr.Zero;
        }

        [DllImport("d3d11")]
        static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, int flags, IntPtr levels,
            int count, int sdk, out IDevice device, IntPtr level, out IContext immediate);
        [DllImport("d3d11", PreserveSig = false)]
        static extern void CreateDirect3D11DeviceFromDXGIDevice(IDxgiDevice device, out IntPtr wrapper);

        [StructLayout(LayoutKind.Sequential)]
        struct Texture
        {
            public int Width, Height, Mips, ArraySize, Format, Samples, Quality, Usage, Bind, CpuAccess, Misc;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Mapped { public IntPtr Pixels; public int Pitch, Depth; }

        [ComImport, Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICaptureItemInterop { void CreateForWindow(IntPtr window, ref Guid iid, out IntPtr item); }

        [ComImport, Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDxgiDevice { }

        [ComImport, Guid("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISurfaceAccess { void GetInterface(ref Guid iid, out IntPtr texture); }

        [ComImport, Guid("db6f6ddb-ac77-4e88-8253-819df9bbf140"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void _VtblGap1_2();
            void CreateTexture2D(ref Texture desc, IntPtr initial, out IntPtr texture);
        }

        [ComImport, Guid("c0bfa96c-e089-44fb-8eaf-26f8796190da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContext
        {
            void _VtblGap1_11();
            [PreserveSig] int Map(IntPtr resource, int index, int mode, int flags, out Mapped data);
            [PreserveSig] void Unmap(IntPtr resource, int index);
            void _VtblGap2_31();
            [PreserveSig] void CopyResource(IntPtr dest, IntPtr source);
        }
    }
}
