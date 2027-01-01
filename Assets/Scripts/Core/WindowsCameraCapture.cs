#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace CardGame.Core
{
    /// <summary>
    /// Native Windows Media Foundation (IMFSourceReader) webcam capture backend.
    /// Safe C# 9.0 (no unsafe blocks, zero external DLLs). Bypasses Unity's Windows
    /// DirectShow WebCamTexture teardown bug that locks the camera on the 2nd open.
    /// </summary>
    public sealed class WindowsCameraCapture : IDisposable
    {
        private const uint MF_VERSION = 0x00020070u;
        private const uint MFSTARTUP_NOSOCKET = 0x1u;
        private const uint COINIT_MULTITHREADED = 0x0u;
        private const uint MF_SOURCE_READER_FIRST_VIDEO_STREAM = 0xFFFFFFFCu;
        private const int S_OK = 0;
        private const int S_FALSE = 1;
        private const uint MF_SOURCE_READERF_ERROR = 0x00000001u;
        private const uint MF_SOURCE_READERF_ENDOFSTREAM = 0x00000002u;

        private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE = new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
        private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID = new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
        private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME = new Guid("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
        private static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
        private static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        private static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        private static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        private static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
        private static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00aa00389b71");
        private static readonly Guid IID_IMFMediaSource = new Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66");

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFStartup(uint version, uint dwFlags);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFShutdown();

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateAttributes(out IntPtr ppMFAttributes, uint cInitialSize);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateMediaType(out IntPtr ppMFType);

        [DllImport("mf.dll", ExactSpelling = true)]
        private static extern int MFEnumDeviceSources(IntPtr pAttributes, out IntPtr pppSourceActivate, out uint pcSourceActivate);

        [DllImport("mfreadwrite.dll", ExactSpelling = true)]
        private static extern int MFCreateSourceReaderFromMediaSource(IntPtr pMediaSource, IntPtr pAttributes, out IntPtr ppSourceReader);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void CoTaskMemFree(IntPtr pv);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void CoUninitialize();

        // IMFAttributes vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AttrGetUINT32(IntPtr self, ref Guid guidKey, out uint punValue);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AttrGetUINT64(IntPtr self, ref Guid guidKey, out ulong punValue);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AttrGetAllocatedString(IntPtr self, ref Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AttrSetUINT32(IntPtr self, ref Guid guidKey, uint unValue);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AttrSetUINT64(IntPtr self, ref Guid guidKey, ulong unValue);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AttrSetGUID(IntPtr self, ref Guid guidKey, ref Guid guidValue);

        // IMFActivate vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ActivateObjectFn(IntPtr self, ref Guid riid, out IntPtr ppv);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ShutdownObjectFn(IntPtr self);

        // IMFMediaSource vtable delegate
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MediaSourceShutdownFn(IntPtr self);

        // IMFSourceReader vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReaderSetStreamSelectionFn(IntPtr self, uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] bool fSelected);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReaderGetNativeMediaTypeFn(IntPtr self, uint dwStreamIndex, uint dwMediaTypeIndex, out IntPtr ppMediaType);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReaderGetCurrentMediaTypeFn(IntPtr self, uint dwStreamIndex, out IntPtr ppMediaType);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReaderSetCurrentMediaTypeFn(IntPtr self, uint dwStreamIndex, IntPtr pdwReserved, IntPtr pMediaType);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReaderReadSampleFn(
            IntPtr self,
            uint dwStreamIndex,
            uint dwControlFlags,
            out uint pdwActualStreamIndex,
            out uint pdwStreamFlags,
            out long pllTimestamp,
            out IntPtr ppSample);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReaderFlushFn(IntPtr self, uint dwStreamIndex);

        // IMFSample vtable delegate
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SampleConvertToContiguousBufferFn(IntPtr self, out IntPtr ppBuffer);

        // IMFMediaBuffer vtable delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BufferLockFn(IntPtr self, out IntPtr ppbBuffer, out uint pcbMaxLength, out uint pcbCurrentLength);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BufferUnlockFn(IntPtr self);

        private static T GetVtableDelegate<T>(IntPtr comPtr, int slot) where T : Delegate
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
        }

        private static void SafeRelease(ref IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                Marshal.Release(ptr);
                ptr = IntPtr.Zero;
            }
        }

        private static string GetFriendlyName(IntPtr activate)
        {
            var getStr = GetVtableDelegate<AttrGetAllocatedString>(activate, 13);
            Guid key = MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME;
            IntPtr namePtr = IntPtr.Zero;
            int hr = getStr(activate, ref key, out namePtr, out _);
            if (hr >= 0 && namePtr != IntPtr.Zero)
            {
                try { return Marshal.PtrToStringUni(namePtr) ?? ""; }
                finally { CoTaskMemFree(namePtr); }
            }
            return "";
        }

        public static string[] GetDeviceNames()
        {
            bool coInit = false;
            bool mfInit = false;
            IntPtr attrs = IntPtr.Zero;
            IntPtr devicesPtr = IntPtr.Zero;
            uint count = 0;
            try
            {
                int coHr = CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED);
                coInit = (coHr == S_OK || coHr == S_FALSE);
                if (MFStartup(MF_VERSION, MFSTARTUP_NOSOCKET) < 0) return Array.Empty<string>();
                mfInit = true;

                if (MFCreateAttributes(out attrs, 1) < 0) return Array.Empty<string>();
                var setGuid = GetVtableDelegate<AttrSetGUID>(attrs, 24);
                Guid key = MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE;
                Guid val = MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID;
                if (setGuid(attrs, ref key, ref val) < 0) return Array.Empty<string>();

                if (MFEnumDeviceSources(attrs, out devicesPtr, out count) < 0 || count == 0 || devicesPtr == IntPtr.Zero)
                    return Array.Empty<string>();

                var names = new List<string>((int)count);
                for (int i = 0; i < (int)count; i++)
                {
                    IntPtr act = Marshal.ReadIntPtr(devicesPtr, i * IntPtr.Size);
                    if (act != IntPtr.Zero) names.Add(GetFriendlyName(act));
                }
                return names.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
            finally
            {
                if (devicesPtr != IntPtr.Zero)
                {
                    for (int i = 0; i < (int)count; i++)
                    {
                        IntPtr act = Marshal.ReadIntPtr(devicesPtr, i * IntPtr.Size);
                        if (act != IntPtr.Zero) Marshal.Release(act);
                    }
                    CoTaskMemFree(devicesPtr);
                }
                SafeRelease(ref attrs);
                if (mfInit) MFShutdown();
                if (coInit) CoUninitialize();
            }
        }

        private readonly object _frameLock = new object();
        private volatile bool _stopRequested;
        private volatile bool _isRunning;
        private Thread _thread;
        private ManualResetEventSlim _initDone;
        private byte[] _rawBuf;
        private byte[] _rgbaReady;
        private byte[] _rgbaBack;
        private int _frameW;
        private int _frameH;
        private int _frameSerial;
        private int _consumedSerial;

        public bool IsRunning => _isRunning;
        public int Width { get; private set; }
        public int Height { get; private set; }
        public string DeviceName { get; private set; } = "";
        public string LastError { get; private set; } = "";

        public bool Start(string requestedDeviceName, int requestedWidth, int requestedHeight)
        {
            Dispose();
            _stopRequested = false;
            _isRunning = false;
            LastError = "";
            Width = 0;
            Height = 0;
            DeviceName = "";
            _frameSerial = 0;
            _consumedSerial = 0;
            _initDone = new ManualResetEventSlim(false);

            string reqName = requestedDeviceName ?? "";
            int reqW = requestedWidth > 0 ? requestedWidth : 1280;
            int reqH = requestedHeight > 0 ? requestedHeight : 720;

            _thread = new Thread(() => CaptureLoop(reqName, reqW, reqH))
            {
                IsBackground = true,
                Name = "WindowsMfCamera"
            };
            _thread.Start();

            bool signaled = _initDone.Wait(4000);
            if (!signaled && string.IsNullOrEmpty(LastError))
            {
                LastError = "Windows Media Foundation camera init timed out.";
                _stopRequested = true;
            }
            return _isRunning;
        }

        public bool TryCopyLatestFrame(ref byte[] rgbaOut, out int width, out int height)
        {
            lock (_frameLock)
            {
                if (_frameSerial == _consumedSerial || _rgbaReady == null || _frameW <= 0 || _frameH <= 0)
                {
                    width = 0;
                    height = 0;
                    return false;
                }
                int len = _frameW * _frameH * 4;
                if (rgbaOut == null || rgbaOut.Length != len) rgbaOut = new byte[len];
                Buffer.BlockCopy(_rgbaReady, 0, rgbaOut, 0, len);
                width = _frameW;
                height = _frameH;
                _consumedSerial = _frameSerial;
                return true;
            }
        }

        public bool TryCopyLatestFrame(ref Color32[] pixelsOut, out int width, out int height)
        {
            lock (_frameLock)
            {
                if (_frameSerial == _consumedSerial || _rgbaReady == null || _frameW <= 0 || _frameH <= 0)
                {
                    width = 0;
                    height = 0;
                    return false;
                }
                int count = _frameW * _frameH;
                if (pixelsOut == null || pixelsOut.Length != count) pixelsOut = new Color32[count];
                byte[] src = _rgbaReady;
                for (int i = 0; i < count; i++)
                {
                    int idx = i * 4;
                    pixelsOut[i] = new Color32(src[idx], src[idx + 1], src[idx + 2], src[idx + 3]);
                }
                width = _frameW;
                height = _frameH;
                _consumedSerial = _frameSerial;
                return true;
            }
        }

        public void Dispose()
        {
            _stopRequested = true;
            _isRunning = false;
            var t = _thread;
            _thread = null;
            if (t != null && t != Thread.CurrentThread)
            {
                t.Join(2500);
            }
            var ev = _initDone;
            _initDone = null;
            if (ev != null) ev.Dispose();
        }

        private void CaptureLoop(string requestedDeviceName, int requestedWidth, int requestedHeight)
        {
            bool coInit = false;
            bool mfInit = false;
            IntPtr enumAttrs = IntPtr.Zero;
            IntPtr devicesPtr = IntPtr.Zero;
            uint deviceCount = 0;
            IntPtr selectedActivate = IntPtr.Zero;
            IntPtr mediaSource = IntPtr.Zero;
            IntPtr readerAttrs = IntPtr.Zero;
            IntPtr sourceReader = IntPtr.Zero;

            try
            {
                int hr = CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED);
                coInit = (hr == S_OK || hr == S_FALSE);

                hr = MFStartup(MF_VERSION, MFSTARTUP_NOSOCKET);
                if (hr < 0) { Fail($"MFStartup failed: 0x{hr:X8}"); return; }
                mfInit = true;

                hr = MFCreateAttributes(out enumAttrs, 1);
                if (hr < 0) { Fail($"MFCreateAttributes(enum) failed: 0x{hr:X8}"); return; }

                var setGuid = GetVtableDelegate<AttrSetGUID>(enumAttrs, 24);
                Guid keySourceType = MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE;
                Guid valVidCap = MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID;
                hr = setGuid(enumAttrs, ref keySourceType, ref valVidCap);
                if (hr < 0) { Fail($"SetGUID(VIDCAP) failed: 0x{hr:X8}"); return; }

                hr = MFEnumDeviceSources(enumAttrs, out devicesPtr, out deviceCount);
                if (hr < 0 || deviceCount == 0 || devicesPtr == IntPtr.Zero)
                {
                    Fail($"No video capture devices found (hr=0x{hr:X8}).");
                    return;
                }

                int chosen = 0;
                if (!string.IsNullOrEmpty(requestedDeviceName))
                {
                    for (int i = 0; i < (int)deviceCount; i++)
                    {
                        IntPtr act = Marshal.ReadIntPtr(devicesPtr, i * IntPtr.Size);
                        if (act != IntPtr.Zero && string.Equals(GetFriendlyName(act), requestedDeviceName, StringComparison.OrdinalIgnoreCase))
                        {
                            chosen = i;
                            break;
                        }
                    }
                }

                selectedActivate = Marshal.ReadIntPtr(devicesPtr, chosen * IntPtr.Size);
                DeviceName = GetFriendlyName(selectedActivate);

                var activateObj = GetVtableDelegate<ActivateObjectFn>(selectedActivate, 33);
                Guid iidSource = IID_IMFMediaSource;
                hr = activateObj(selectedActivate, ref iidSource, out mediaSource);
                if (hr < 0 || mediaSource == IntPtr.Zero)
                {
                    Fail($"ActivateObject failed for '{DeviceName}': 0x{hr:X8}");
                    return;
                }

                hr = MFCreateAttributes(out readerAttrs, 1);
                if (hr < 0) { Fail($"MFCreateAttributes(reader) failed: 0x{hr:X8}"); return; }
                var setU32 = GetVtableDelegate<AttrSetUINT32>(readerAttrs, 21);
                Guid keyEnableProc = MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                setU32(readerAttrs, ref keyEnableProc, 1u);

                hr = MFCreateSourceReaderFromMediaSource(mediaSource, readerAttrs, out sourceReader);
                if (hr < 0 || sourceReader == IntPtr.Zero)
                {
                    Fail($"MFCreateSourceReaderFromMediaSource failed: 0x{hr:X8}");
                    return;
                }

                var setSel = GetVtableDelegate<ReaderSetStreamSelectionFn>(sourceReader, 4);
                hr = setSel(sourceReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, true);
                if (hr < 0) { Fail($"SetStreamSelection failed: 0x{hr:X8}"); return; }

                // Choose best native media type closest to requestedWidth x requestedHeight,
                // then select it natively BEFORE requesting RGB32 video-processing conversion.
                uint bestW = 0, bestH = 0;
                IntPtr bestNativeType = IntPtr.Zero;
                int bestScore = int.MaxValue;
                var getNative = GetVtableDelegate<ReaderGetNativeMediaTypeFn>(sourceReader, 5);
                Guid keyFrameSize = MF_MT_FRAME_SIZE;
                for (uint i = 0; i < 64; i++)
                {
                    IntPtr nt = IntPtr.Zero;
                    if (getNative(sourceReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, i, out nt) < 0 || nt == IntPtr.Zero)
                        break;
                    bool keep = false;
                    try
                    {
                        var getU64 = GetVtableDelegate<AttrGetUINT64>(nt, 8);
                        if (getU64(nt, ref keyFrameSize, out ulong fs) >= 0)
                        {
                            uint nw = (uint)(fs >> 32);
                            uint nh = (uint)(fs & 0xFFFFFFFFu);
                            if (nw >= 640 && nh >= 360)
                            {
                                int dw = (int)nw - requestedWidth;
                                int dh = (int)nh - requestedHeight;
                                int penalty = (nw > requestedWidth ? 100000 : 0);
                                int score = penalty + Math.Abs(dw) + Math.Abs(dh);
                                if (score < bestScore)
                                {
                                    bestScore = score;
                                    bestW = nw;
                                    bestH = nh;
                                    SafeRelease(ref bestNativeType);
                                    bestNativeType = nt;
                                    keep = true;
                                }
                            }
                        }
                    }
                    finally
                    {
                        if (!keep) SafeRelease(ref nt);
                    }
                }

                var setCurrent = GetVtableDelegate<ReaderSetCurrentMediaTypeFn>(sourceReader, 7);
                if (bestNativeType != IntPtr.Zero)
                {
                    try { setCurrent(sourceReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, bestNativeType); }
                    finally { SafeRelease(ref bestNativeType); }
                }

                bool mediaTypeSet = false;
                if (bestW > 0 && bestH > 0)
                {
                    mediaTypeSet = TrySetRgb32MediaType(sourceReader, setCurrent, bestW, bestH, out hr);
                }
                if (!mediaTypeSet)
                {
                    mediaTypeSet = TrySetRgb32MediaType(sourceReader, setCurrent, 0, 0, out hr);
                }
                if (!mediaTypeSet)
                {
                    Fail($"SetCurrentMediaType(RGB32) failed: 0x{hr:X8}");
                    return;
                }

                // Read negotiated output size and stride
                IntPtr curType = IntPtr.Zero;
                var getCurrent = GetVtableDelegate<ReaderGetCurrentMediaTypeFn>(sourceReader, 6);
                hr = getCurrent(sourceReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, out curType);
                if (hr < 0 || curType == IntPtr.Zero)
                {
                    Fail($"GetCurrentMediaType failed: 0x{hr:X8}");
                    return;
                }

                int stride;
                try
                {
                    var getU64 = GetVtableDelegate<AttrGetUINT64>(curType, 8);
                    if (getU64(curType, ref keyFrameSize, out ulong fs) < 0)
                    {
                        Fail("Could not read MF_MT_FRAME_SIZE from negotiated media type.");
                        return;
                    }
                    Width = (int)(fs >> 32);
                    Height = (int)(fs & 0xFFFFFFFFu);

                    var getU32 = GetVtableDelegate<AttrGetUINT32>(curType, 7);
                    Guid keyStride = MF_MT_DEFAULT_STRIDE;
                    if (getU32(curType, ref keyStride, out uint rawStride) >= 0)
                        stride = unchecked((int)rawStride);
                    else
                        stride = Width * 4;
                }
                finally
                {
                    SafeRelease(ref curType);
                }

                if (Width <= 0 || Height <= 0)
                {
                    Fail($"Invalid frame size: {Width}x{Height}");
                    return;
                }

                _isRunning = true;
                _initDone?.Set();

                var readSample = GetVtableDelegate<ReaderReadSampleFn>(sourceReader, 9);
                int consecutiveErrors = 0;

                while (!_stopRequested)
                {
                    IntPtr sample = IntPtr.Zero;
                    hr = readSample(
                        sourceReader,
                        MF_SOURCE_READER_FIRST_VIDEO_STREAM,
                        0,
                        out _,
                        out uint flags,
                        out _,
                        out sample);

                    if (hr < 0 || (flags & MF_SOURCE_READERF_ERROR) != 0)
                    {
                        SafeRelease(ref sample);
                        consecutiveErrors++;
                        if (consecutiveErrors > 10)
                        {
                            LastError = $"ReadSample error: 0x{hr:X8} (flags=0x{flags:X})";
                            break;
                        }
                        Thread.Sleep(20);
                        continue;
                    }

                    if ((flags & MF_SOURCE_READERF_ENDOFSTREAM) != 0)
                    {
                        SafeRelease(ref sample);
                        break;
                    }

                    if (sample == IntPtr.Zero)
                    {
                        Thread.Sleep(5);
                        continue;
                    }

                    consecutiveErrors = 0;
                    IntPtr buffer = IntPtr.Zero;
                    bool locked = false;
                    try
                    {
                        var toContig = GetVtableDelegate<SampleConvertToContiguousBufferFn>(sample, 41);
                        if (toContig(sample, out buffer) < 0 || buffer == IntPtr.Zero) continue;

                        var lockFn = GetVtableDelegate<BufferLockFn>(buffer, 3);
                        if (lockFn(buffer, out IntPtr dataPtr, out _, out uint curLen) < 0 || dataPtr == IntPtr.Zero || curLen == 0)
                            continue;
                        locked = true;

                        int byteLen = (int)curLen;
                        if (_rawBuf == null || _rawBuf.Length < byteLen) _rawBuf = new byte[byteLen];
                        Marshal.Copy(dataPtr, _rawBuf, 0, byteLen);
                    }
                    finally
                    {
                        if (locked && buffer != IntPtr.Zero)
                        {
                            var unlockFn = GetVtableDelegate<BufferUnlockFn>(buffer, 4);
                            unlockFn(buffer);
                        }
                        SafeRelease(ref buffer);
                        SafeRelease(ref sample);
                    }

                    int w = Width;
                    int h = Height;
                    int rgbaLen = w * h * 4;
                    if (_rgbaBack == null || _rgbaBack.Length != rgbaLen) _rgbaBack = new byte[rgbaLen];

                    int absStride = Math.Abs(stride);
                    if (absStride < w * 4) absStride = w * 4;
                    bool topDown = stride >= 0;

                    if (_rawBuf.Length < absStride * h) continue;

                    // Convert BGRX -> RGBA, flipping vertically when top-down so output is Unity bottom-up RGBA.
                    for (int y = 0; y < h; y++)
                    {
                        int srcY = topDown ? (h - 1 - y) : y;
                        int srcRow = srcY * absStride;
                        int dstRow = y * w * 4;
                        for (int x = 0; x < w; x++)
                        {
                            int s = srcRow + x * 4;
                            int d = dstRow + x * 4;
                            _rgbaBack[d] = _rawBuf[s + 2];     // R
                            _rgbaBack[d + 1] = _rawBuf[s + 1]; // G
                            _rgbaBack[d + 2] = _rawBuf[s];     // B
                            _rgbaBack[d + 3] = 255;            // A
                        }
                    }

                    lock (_frameLock)
                    {
                        byte[] tmp = _rgbaReady;
                        _rgbaReady = _rgbaBack;
                        _rgbaBack = tmp;
                        _frameW = w;
                        _frameH = h;
                        _frameSerial++;
                    }
                }
            }
            catch (Exception ex)
            {
                Fail(ex.Message);
            }
            finally
            {
                _isRunning = false;
                if (sourceReader != IntPtr.Zero)
                {
                    try
                    {
                        var flush = GetVtableDelegate<ReaderFlushFn>(sourceReader, 10);
                        flush(sourceReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM);
                    }
                    catch { }
                    SafeRelease(ref sourceReader);
                }
                SafeRelease(ref readerAttrs);
                if (mediaSource != IntPtr.Zero)
                {
                    try
                    {
                        var shutdown = GetVtableDelegate<MediaSourceShutdownFn>(mediaSource, 12);
                        shutdown(mediaSource);
                    }
                    catch { }
                    SafeRelease(ref mediaSource);
                }
                if (selectedActivate != IntPtr.Zero)
                {
                    try
                    {
                        var shutdownObj = GetVtableDelegate<ShutdownObjectFn>(selectedActivate, 34);
                        shutdownObj(selectedActivate);
                    }
                    catch { }
                    selectedActivate = IntPtr.Zero;
                }
                if (devicesPtr != IntPtr.Zero)
                {
                    for (int i = 0; i < (int)deviceCount; i++)
                    {
                        IntPtr act = Marshal.ReadIntPtr(devicesPtr, i * IntPtr.Size);
                        if (act != IntPtr.Zero) Marshal.Release(act);
                    }
                    CoTaskMemFree(devicesPtr);
                }
                SafeRelease(ref enumAttrs);
                if (mfInit) MFShutdown();
                if (coInit) CoUninitialize();
                _initDone?.Set();
            }
        }

        private static bool TrySetRgb32MediaType(IntPtr sourceReader, ReaderSetCurrentMediaTypeFn setCurrent, uint w, uint h, out int hr)
        {
            IntPtr mt = IntPtr.Zero;
            hr = MFCreateMediaType(out mt);
            if (hr < 0 || mt == IntPtr.Zero) return false;
            try
            {
                var setGuid = GetVtableDelegate<AttrSetGUID>(mt, 24);
                Guid keyMajor = MF_MT_MAJOR_TYPE;
                Guid valVideo = MFMediaType_Video;
                hr = setGuid(mt, ref keyMajor, ref valVideo);
                if (hr < 0) return false;

                Guid keySub = MF_MT_SUBTYPE;
                Guid valRgb32 = MFVideoFormat_RGB32;
                hr = setGuid(mt, ref keySub, ref valRgb32);
                if (hr < 0) return false;

                if (w > 0 && h > 0)
                {
                    var setU64 = GetVtableDelegate<AttrSetUINT64>(mt, 22);
                    Guid keySize = MF_MT_FRAME_SIZE;
                    ulong packed = ((ulong)w << 32) | h;
                    setU64(mt, ref keySize, packed);
                }

                hr = setCurrent(sourceReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, mt);
                return hr >= 0;
            }
            finally
            {
                SafeRelease(ref mt);
            }
        }

        private void Fail(string msg)
        {
            LastError = msg;
            _isRunning = false;
            _initDone?.Set();
        }
    }
}
#endif
