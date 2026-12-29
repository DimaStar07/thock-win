using System;
using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace ThockWin.Core
{
    /// <summary>
    /// Cheap "is any other app playing sound" / "is any app recording" detector via
    /// WASAPI peak meters. Only queries sessions of the default device.
    /// </summary>
    internal static class NaudioWatcher
    {
        public static bool IsOtherAudioPlaying()
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) return false;
                using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var sessions = device.AudioSessionManager.Sessions;
                int myPid = Process.GetCurrentProcess().Id;
                for (int i = 0; i < sessions.Count; i++)
                {
                    var s = sessions[i];
                    if (s.GetProcessID == myPid) continue;
                    // State: 0 inactive, 1 active, 2 expired (compare as int to avoid enum namespace churn)
                    try { if ((int)s.State != 1) continue; } catch (Exception) { }
                    if (s.AudioMeterInformation.MasterPeakValue > 0.005f) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        public static bool IsCaptureActive()
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)) return false;
                using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                return device.AudioMeterInformation.MasterPeakValue > 0.005f;
            }
            catch (Exception) { return false; }
        }
    }
}
