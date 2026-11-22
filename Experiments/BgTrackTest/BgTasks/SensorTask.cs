using System;
using Windows.ApplicationModel.Background;

namespace BgTasks
{
    // Background task started by a DeviceUseTrigger: documented as the way to read sensors while the app is not in the foreground.
    public sealed class SensorTask : IBackgroundTask
    {
        private BackgroundTaskDeferral _deferral;
        private SensorLogger _logger;

        public void Run(IBackgroundTaskInstance taskInstance)
        {
            _deferral = taskInstance.GetDeferral();
            _logger = new SensorLogger("duse");
            _logger.Note("task Run (DeviceUseTrigger)");
            taskInstance.Canceled += TaskInstance_Canceled;
            _logger.Start();
        }

        private async void TaskInstance_Canceled(IBackgroundTaskInstance sender, BackgroundTaskCancellationReason reason)
        {
            _logger.Note("task canceled: " + reason);
            try
            {
                await _logger.StopAsync();
            }
            finally
            {
                _deferral.Complete();
            }
        }
    }
}
