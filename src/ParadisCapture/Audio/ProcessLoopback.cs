using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wasapi.CoreAudioApi.Interfaces;

namespace ParadisCapture.Audio;

/// <summary>
/// Opens a WASAPI loopback stream that carries only one process's sound (and its child
/// processes'), using Windows' process loopback virtual device. Available on Windows 10 build
/// 20348 and later, which includes every Windows 11.
///
/// <para>NAudio has the interfaces but no way to pass activation parameters, so the activation
/// call itself is done here. Call it from an MTA thread (the capture thread), so the audio client
/// it returns can be used from that same thread.</para>
/// </summary>
internal static class ProcessLoopback
{
    private const string VirtualDevicePath = "VAD\\Process_Loopback";
    private static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    private const ushort VT_BLOB = 65;
    private const int AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK = 1;
    private const int PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE = 0;

    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348);

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParams
    {
        public int ActivationType;
        public uint TargetProcessId;
        public int ProcessLoopbackMode;
    }

    /// <summary>PROPVARIANT holding a VT_BLOB (x64 layout: vt, 3 reserved words, then BLOB).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariantBlob
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public uint cbSize;
        [FieldOffset(16)] public IntPtr pBlobData;
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    /// <summary>Activates the audio client, or throws if Windows refuses or doesn't answer in time.</summary>
    public static AudioClient Activate(uint processId, TimeSpan timeout)
    {
        if (!IsSupported) throw new PlatformNotSupportedException("App-only audio needs Windows 10 build 20348 or later.");

        int paramsSize = Marshal.SizeOf<ActivationParams>();
        IntPtr pParams = Marshal.AllocHGlobal(paramsSize);
        IntPtr pVariant = Marshal.AllocHGlobal(Marshal.SizeOf<PropVariantBlob>());
        bool canFree = true;
        try
        {
            Marshal.StructureToPtr(new ActivationParams
            {
                ActivationType = AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK,
                TargetProcessId = processId,
                ProcessLoopbackMode = PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE,
            }, pParams, false);
            Marshal.StructureToPtr(new PropVariantBlob { vt = VT_BLOB, cbSize = (uint)paramsSize, pBlobData = pParams }, pVariant, false);

            var handler = new CompletionHandler();
            ActivateAudioInterfaceAsync(VirtualDevicePath, IID_IAudioClient, pVariant, handler, out var operation);
            if (!handler.Done.Wait(timeout))
            {
                // Windows may still read the parameters later; leak these few bytes rather than free them under it.
                canFree = false;
                throw new TimeoutException("Windows didn't open the app's audio in time.");
            }
            GC.KeepAlive(operation);
            if (handler.Error != null) throw handler.Error;
            if (handler.Result is not IAudioClient client) throw new InvalidOperationException("Windows returned no audio client for the app.");
            return new AudioClient(client);
        }
        finally
        {
            if (canFree)
            {
                Marshal.FreeHGlobal(pParams);
                Marshal.FreeHGlobal(pVariant);
            }
        }
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject { }

    private sealed class CompletionHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new(false);
        public object? Result;
        public Exception? Error;

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation)
        {
            try
            {
                activateOperation.GetActivateResult(out int hr, out object activated);
                if (hr < 0) Error = Marshal.GetExceptionForHR(hr) ?? new COMException("Process loopback activation failed", hr);
                else Result = activated;
            }
            catch (Exception ex)
            {
                Error = ex;
            }
            finally
            {
                Done.Set();
            }
        }
    }
}
