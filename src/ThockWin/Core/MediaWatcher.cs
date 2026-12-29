using System;
using System.Collections.Generic;

namespace ThockWin.Core
{
    /// <summary>
    /// Auto-mute "when music is playing" and "when another app uses the microphone".
    /// Music: Windows media session (SMTC) playback status via WinRT is awkward from
    /// .NET 8 without CsWinRT, so use the reliable portable approach: Windows audio
    /// session peak metering for other processes (excluding ourselves) on render.
    /// Microphone: peak metering of capture sessions.
    /// Implemented lazily; when unavailable the flags just stay false.
    /// </summary>
    public sealed class MediaWatcher : IDisposable
    {
        private System.Threading.Timer _timer;
        private bool _musicPlaying, _micActive;

        public bool IsMusicPlaying => _musicPlaying;
        public bool IsMicrophoneActive => _micActive;

        public void Start()
        {
            if (_timer != null) return;
            _timer = new System.Threading.Timer(_ => Poll(), null, 1500, 1500);
        }

        private void Poll()
        {
            try
            {
                _musicPlaying = NaudioWatcher.IsOtherAudioPlaying();
                _micActive = NaudioWatcher.IsCaptureActive();
            }
            catch (Exception)
            {
                _musicPlaying = false;
                _micActive = false;
            }
        }

        public void Dispose()
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
