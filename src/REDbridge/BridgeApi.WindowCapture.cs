// SPDX-License-Identifier: GPL-3.0-only
//
// window.capture (REDbridge #35, for EDGEfactory's Game block): live JPEG pictures of one window through
// Windows.Graphics.Capture. Written for REDbridge from the findings of EDGEfactory's trial (MIT,
// Copyright (c) 2026 Edgemodders, posted on REDbridge #35 on 2026-12-29): a D3D11 device handed to the capture API,
// a borderless session with no cursor, and Windows' own JPEG encoder. Unlike the trial it needs no Direct3D binding:
// each frame is copied into a SoftwareBitmap and encoded from there.
//
// REDbridge is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License, version 3 only, as published by the Free Software Foundation. It is
// distributed WITHOUT ANY WARRANTY; see the LICENSE file.

using System.Diagnostics;
using System.Runtime.InteropServices;
using StreamJsonRpc;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace REDbridge;

public sealed partial class BridgeApi
{
    /// <summary>What <c>window.capture</c> answers: the window it captures and its size now.</summary>
    public sealed record CaptureStarted(long Hwnd, string Class, int Width, int Height, int Fps, int? MaxWidth, double Quality);

    private WindowCapture? _capture;
    private readonly object _captureLock = new();

    /// <summary>
    /// Starts sending live pictures of a window, the game's <c>W2ViewportClass</c> by default, as
    /// <c>window.picture</c> notifications: <c>{ seq, width, height, jpeg }</c> (base64), with <c>cut</c> while
    /// <c>window.dock</c>'s region is set and <c>minimized</c> when the window is. At most <paramref name="fps"/> a
    /// second (30 by default), none while the last is still being written, at most <paramref name="maxWidth"/> wide
    /// (never wider than the window), JPEG <paramref name="quality"/> 0.1 to 1 (0.8). No cursor, no border where
    /// Windows allows it, no input, no change to the window, nothing on disk. A capture already running is stopped
    /// first. <c>window.captureEnded { reason }</c> says when it ends. Behind <c>--windows</c>.
    /// </summary>
    [JsonRpcMethod("window.capture")]
    public CaptureStarted WindowCaptureStart(string? @class = null, int? pid = null, long? hwnd = null, int? maxWidth = null, int fps = 30, double quality = 0.8)
    {
        RequireWindows();
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362))
        {
            throw new PlatformNotSupportedException("window.capture needs Windows 10 1903 or later (Windows.Graphics.Capture)");
        }
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new PlatformNotSupportedException("Windows.Graphics.Capture is not supported here");
        }
        if (fps is < 1 or > 60)
        {
            throw new ArgumentException("fps is 1 to 60");
        }
        if (maxWidth is < 16)
        {
            throw new ArgumentException("maxWidth is 16 or more");
        }
        if (quality is < 0.1 or > 1)
        {
            throw new ArgumentException("quality is 0.1 to 1");
        }
        var cls = @class ?? "W2ViewportClass";
        var target = hwnd is long h ? new IntPtr(h) : Win.FindTop(cls, pid);
        if (target == IntPtr.Zero || !Win.IsWindow(target))
        {
            throw new InvalidOperationException(hwnd is not null ? $"No window {hwnd}" : $"No top-level window of class '{cls}'{(pid is null ? "" : $" in process {pid}")}");
        }
        WindowCapture capture;
        lock (_captureLock)
        {
            _capture?.Stop("replaced");
            capture = _capture = new WindowCapture(this, target, fps, maxWidth, quality);
        }
        var size = capture.Start();
        return new CaptureStarted(target.ToInt64(), Win.Describe(target).Class, size.Width, size.Height, fps, maxWidth, quality);
    }

    /// <summary>Stops the pictures; false when none were being sent.</summary>
    [JsonRpcMethod("window.captureStop")]
    public bool WindowCaptureStop()
    {
        RequireWindows();
        WindowCapture? capture;
        lock (_captureLock)
        {
            capture = _capture;
            _capture = null;
        }
        capture?.Stop("stopped");
        return capture is not null;
    }

    /// <summary>Stops the capture at exit.</summary>
    public void StopCaptureForExit()
    {
        WindowCapture? capture;
        lock (_captureLock)
        {
            capture = _capture;
            _capture = null;
        }
        capture?.Stop("exit");
    }

    private bool DockCut(IntPtr window)
    {
        lock (_dockLock)
        {
            return _docker is { } d && d.Game == window && d.Cut;
        }
    }

    private void CaptureGone(WindowCapture capture)
    {
        lock (_captureLock)
        {
            if (_capture == capture)
            {
                _capture = null;
            }
        }
    }

    private sealed class WindowCapture
    {
        private readonly BridgeApi _api;
        private readonly IntPtr _window;
        private readonly int _fps;
        private readonly int? _maxWidth;
        private readonly double _quality;
        private readonly object _gate = new();
        private IDirect3DDevice? _device;
        private GraphicsCaptureItem? _item;
        private Direct3D11CaptureFramePool? _pool;
        private GraphicsCaptureSession? _session;
        private Windows.Graphics.SizeInt32 _size;
        private long _lastMs = long.MinValue / 2;
        private int _busy;
        private long _seq;
        private string? _ended;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Timer? _watch;

        public WindowCapture(BridgeApi api, IntPtr window, int fps, int? maxWidth, double quality)
        {
            _api = api;
            _window = window;
            _fps = fps;
            _maxWidth = maxWidth;
            _quality = quality;
        }

        public Windows.Graphics.SizeInt32 Start()
        {
            _device = CreateDevice();
            var iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760"); // IGraphicsCaptureItem
            var made = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>().CreateForWindow(_window, ref iid);
            _item = GraphicsCaptureItem.FromAbi(made);
            Marshal.Release(made);
            _size = _item.Size;
            _item.Closed += (_, _) => Stop("window closed");
            // The Closed event needs a thread that pumps messages, which REDbridge's request thread is not: watch the window too.
            _watch = new Timer(_ => { if (!Win.IsWindow(_window)) Stop("window closed"); }, null, 500, 500);
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
            _pool.FrameArrived += OnFrame;
            _session = _pool.CreateCaptureSession(_item);
            try
            {
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
                {
                    _session.IsCursorCaptureEnabled = false;
                }
            }
            catch (Exception e) when (e is COMException or InvalidCastException or NotSupportedException)
            {
                _api._host.Log.Info($"window.capture: the cursor cannot be left out here ({e.Message})");
            }
            try
            {
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
                {
                    GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless).AsTask().Wait(2000);
                    _session.IsBorderRequired = false;
                }
            }
            catch (Exception e)
            {
                _api._host.Log.Info($"window.capture: Windows keeps its yellow border round the window ({e.GetBaseException().Message})");
            }
            _session.StartCapture();
            _api._host.Log.Info($"window.capture: started on 0x{_window.ToInt64():X} ({_size.Width}x{_size.Height}, {_fps} a second, max width {_maxWidth?.ToString() ?? "the window's"})");
            return _size;
        }

        public void Stop(string reason)
        {
            lock (_gate)
            {
                if (_ended is not null)
                {
                    return;
                }
                _ended = reason;
                try
                {
                    _session?.Dispose();
                    _pool?.Dispose();
                }
                catch (Exception e)
                {
                    _api._host.Log.Warning($"window.capture: closing: {e.Message}");
                }
                (_device as IDisposable)?.Dispose();
                _watch?.Dispose();
            }
            _api._host.Log.Info($"window.capture: ended ({reason}) after {_seq} pictures");
            _api.CaptureGone(this);
            try
            {
                _api._host.Rpc?.NotifyWithParameterObjectAsync("window.captureEnded", new { reason, pictures = _seq });
            }
            catch (Exception e)
            {
                _api._host.Log.Warning($"window.capture: could not send window.captureEnded: {e.Message}");
            }
        }

        private void OnFrame(Direct3D11CaptureFramePool pool, object _)
        {
            using var frame = pool.TryGetNextFrame();
            if (frame is null || _ended is not null)
            {
                return;
            }
            // A window that changed size: the pool is made again at the new size, as the capture API asks.
            var content = frame.ContentSize;
            if (content.Width != _size.Width || content.Height != _size.Height)
            {
                lock (_gate)
                {
                    if (_ended is null && content.Width > 0 && content.Height > 0)
                    {
                        _size = content;
                        _pool!.Recreate(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
                    }
                }
                return;
            }
            var now = _clock.ElapsedMilliseconds;
            if (now - _lastMs < 1000 / _fps || Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            {
                return; // too soon, or the last picture is still being written
            }
            _lastMs = now;
            SoftwareBitmap bitmap;
            try
            {
                bitmap = SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface, BitmapAlphaMode.Ignore).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                Interlocked.Exchange(ref _busy, 0);
                _api._host.Log.Warning($"window.capture: a frame could not be read: {e.Message}");
                return;
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    using (bitmap)
                    {
                        var (jpeg, w, h) = await Encode(bitmap);
                        var seq = Interlocked.Increment(ref _seq);
                        if (_ended is null && _api._host.Rpc is { } rpc)
                        {
                            await rpc.NotifyWithParameterObjectAsync("window.picture", new
                            {
                                seq,
                                width = w,
                                height = h,
                                windowWidth = bitmap.PixelWidth,
                                windowHeight = bitmap.PixelHeight,
                                cut = _api.DockCut(_window),
                                minimized = Win.IsIconic(_window),
                                jpeg = Convert.ToBase64String(jpeg),
                            });
                        }
                    }
                }
                catch (Exception e)
                {
                    _api._host.Log.Warning($"window.capture: a picture could not be sent: {e.Message}");
                }
                finally
                {
                    Interlocked.Exchange(ref _busy, 0);
                }
            });
        }

        private async Task<(byte[] Jpeg, int Width, int Height)> Encode(SoftwareBitmap bitmap)
        {
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
            if (_maxWidth is int mw && w > mw)
            {
                h = Math.Max(1, (int)Math.Round((double)h * mw / w));
                w = mw;
            }
            using var stream = new InMemoryRandomAccessStream();
            var options = new BitmapPropertySet { { "ImageQuality", new BitmapTypedValue((float)_quality, Windows.Foundation.PropertyType.Single) } };
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, options);
            encoder.SetSoftwareBitmap(bitmap);
            if (w != bitmap.PixelWidth)
            {
                encoder.BitmapTransform.ScaledWidth = (uint)w;
                encoder.BitmapTransform.ScaledHeight = (uint)h;
                encoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Fant;
            }
            await encoder.FlushAsync();
            var bytes = new byte[stream.Size];
            stream.Seek(0);
            using (var reader = new DataReader(stream.GetInputStreamAt(0)))
            {
                await reader.LoadAsync((uint)stream.Size);
                reader.ReadBytes(bytes);
            }
            return (bytes, w, h);
        }

        // A hardware D3D11 device with BGRA support, handed to WinRT as an IDirect3DDevice.
        private static IDirect3DDevice CreateDevice()
        {
            var hr = D3D11CreateDevice(IntPtr.Zero, 1 /* HARDWARE */, IntPtr.Zero, 0x20 /* BGRA_SUPPORT */, IntPtr.Zero, 0, 7, out var d3d, out _, out var context);
            if (hr < 0)
            {
                hr = D3D11CreateDevice(IntPtr.Zero, 5 /* WARP */, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out d3d, out _, out context);
            }
            Marshal.ThrowExceptionForHR(hr);
            try
            {
                var iidDxgi = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C"); // IDXGIDevice
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, ref iidDxgi, out var dxgi));
                try
                {
                    Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var inspectable));
                    try
                    {
                        return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
                    }
                    finally
                    {
                        Marshal.Release(inspectable);
                    }
                }
                finally
                {
                    Marshal.Release(dxgi);
                }
            }
            finally
            {
                Marshal.Release(d3d);
                if (context != IntPtr.Zero)
                {
                    Marshal.Release(context);
                }
            }
        }

        [DllImport("d3d11.dll")]
        private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, out IntPtr device, out int featureLevel, out IntPtr context);

        [DllImport("d3d11.dll")]
        private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IGraphicsCaptureItemInterop
        {
            IntPtr CreateForWindow(IntPtr window, ref Guid iid);
            IntPtr CreateForMonitor(IntPtr monitor, ref Guid iid);
        }
    }
}
