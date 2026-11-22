using System;
using Windows.ApplicationModel.Background;
using Windows.Foundation.Collections;
using Windows.Media.Playback;

namespace BgTasks
{
    // Background audio task used as a keep-alive: it plays a silent file in a loop, and while it plays the task process is
    // not suspended, so the GPS and the accelerometer can be read here. The foreground app starts it with a "start" message.
    public sealed class AudioKeepAliveTask : IBackgroundTask
    {
        private BackgroundTaskDeferral _deferral;
        private SensorLogger _logger;
        private bool _started;

        public void Run(IBackgroundTaskInstance taskInstance)
        {
            _deferral = taskInstance.GetDeferral();
            _logger = new SensorLogger("audio");
            _logger.Note("task Run (task process started)");

            taskInstance.Canceled += TaskInstance_Canceled;
            BackgroundMediaPlayer.MessageReceivedFromForeground += BackgroundMediaPlayer_MessageReceivedFromForeground;
            BackgroundMediaPlayer.Current.MediaEnded += (s, a) => PlaySilence();
            BackgroundMediaPlayer.Current.MediaFailed += (s, a) => _logger.Note("media failed: " + a.ErrorMessage);
            BackgroundMediaPlayer.Current.CurrentStateChanged += (s, a) => _logger.Note("player state " + s.CurrentState);

            Send("ready");
        }

        private void BackgroundMediaPlayer_MessageReceivedFromForeground(object sender, MediaPlayerDataReceivedEventArgs e)
        {
            object command;
            if (!e.Data.TryGetValue("cmd", out command))
            {
                return;
            }

            if ("start".Equals(command))
            {
                if (!_started)
                {
                    _started = true;
                    _logger.Start();
                    PlaySilence();
                }

                Send("started");
            }
            else if ("stop".Equals(command))
            {
                Finish("stop requested");
            }
        }

        private void PlaySilence()
        {
            try
            {
                var player = BackgroundMediaPlayer.Current;
                player.AutoPlay = true;
                player.SetUriSource(new Uri("ms-appx:///Assets/silence.wav"));
            }
            catch (Exception ex)
            {
                _logger.Note("play failed: " + ex.Message);
            }
        }

        private void TaskInstance_Canceled(IBackgroundTaskInstance sender, BackgroundTaskCancellationReason reason)
        {
            Finish("canceled: " + reason);
        }

        private async void Finish(string why)
        {
            _logger.Note("task finishing, " + why);
            try
            {
                await _logger.StopAsync();
            }
            catch (Exception)
            {
            }

            if (_deferral != null)
            {
                _deferral.Complete();
                _deferral = null;
            }
        }

        private static void Send(string message)
        {
            try
            {
                var data = new ValueSet();
                data["status"] = message;
                BackgroundMediaPlayer.SendMessageToForeground(data);
            }
            catch (Exception)
            {
            }
        }
    }
}
