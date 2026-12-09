using System.Runtime.InteropServices;

namespace KhsDualSound.App.Audio;

/// <summary>
/// Wraps Windows undocumented COM IPolicyConfig to switch and restore the default playback device.
/// </summary>
public sealed class PolicyConfigClient
{
    public enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatExPlaceholder
    {
        public short wFormatTag;
    }

    [ComImport]
    [Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigComClass
    {
    }

    [ComImport]
    [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig]
        int GetMixFormat(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            out IntPtr ppFormat);

        [PreserveSig]
        int GetDeviceFormat(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bDefault,
            out IntPtr ppFormat);

        [PreserveSig]
        int ResetDeviceFormat(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);

        [PreserveSig]
        int SetDeviceFormat(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            IntPtr pEndpointFormat,
            IntPtr pMixFormat);

        [PreserveSig]
        int GetProcessingPeriod(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bDefault,
            out long pmftDefaultPeriod,
            out long pmftMinimumPeriod);

        [PreserveSig]
        int SetProcessingPeriod(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            ref long pmftPeriod);

        [PreserveSig]
        int GetShareMode(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            out IntPtr pMode);

        [PreserveSig]
        int SetShareMode(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            IntPtr mode);

        [PreserveSig]
        int GetPropertyValue(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bFxStore,
            IntPtr key,
            IntPtr pv);

        [PreserveSig]
        int SetPropertyValue(
            [MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bFxStore,
            IntPtr key,
            IntPtr pv);

        [PreserveSig]
        int SetDefaultEndpoint(
            [MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId,
            ERole eRole);

        [PreserveSig]
        int SetEndpointVisibility(
            [MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId,
            [MarshalAs(UnmanagedType.Bool)] bool bVisible);
    }

    public bool CanInitialize(out string? error)
    {
        try
        {
            var instance = (IPolicyConfig)new PolicyConfigComClass();
            if (Marshal.IsComObject(instance))
                Marshal.ReleaseComObject(instance);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool TrySetDefaultPlaybackDevice(string deviceId, out string? error)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            error = "Device ID is empty.";
            return false;
        }

        IPolicyConfig? policyConfig = null;
        try
        {
            policyConfig = (IPolicyConfig)new PolicyConfigComClass();
            int hrConsole = policyConfig.SetDefaultEndpoint(deviceId, ERole.Console);
            int hrMultimedia = policyConfig.SetDefaultEndpoint(deviceId, ERole.Multimedia);

            if (hrConsole != 0 || hrMultimedia != 0)
            {
                error = $"SetDefaultEndpoint failed (Console=0x{hrConsole:X8}, Multimedia=0x{hrMultimedia:X8}).";
                return false;
            }

            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (policyConfig != null && Marshal.IsComObject(policyConfig))
            {
                Marshal.ReleaseComObject(policyConfig);
            }
        }
    }
}
