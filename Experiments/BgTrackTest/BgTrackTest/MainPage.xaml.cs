using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using BgTasks;
using Windows.ApplicationModel.Background;
using Windows.Devices.Enumeration;
using Windows.Foundation.Collections;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.System.Display;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace BgTrackTest
{
    // Experiment: can a WinRT (Windows Phone 8.1) app keep reading GPS every second and the accelerometer at 50 Hz while it is
    // minimised or the phone is locked? Each start button is one way of trying; "Vysledek" summarises the logs written by the
    // processes (heartbeat gaps = the process was suspended).
    public sealed partial class MainPage : Page
    {
        private static SensorLogger _foregroundLogger;

        private DisplayRequest _displayRequest;
        private DeviceUseTrigger _deviceUseTrigger;
        private DispatcherTimer _startRetryTimer;
        private int _startRetries;
        private bool _audioStarted;

        public MainPage()
        {
            InitializeComponent();
            BackgroundMediaPlayer.MessageReceivedFromBackground += BackgroundMediaPlayer_MessageReceivedFromBackground;
        }

        public static void Note(string text)
        {
            if (_foregroundLogger != null)
            {
                _foregroundLogger.Note(text);
            }
        }

        public static async Task NoteAndFlushAsync(string text)
        {
            if (_foregroundLogger != null)
            {
                _foregroundLogger.Note(text);
                await _foregroundLogger.FlushAsync();
            }
        }

        private void StartForeground()
        {
            ApplyDisplayRequest();
            if (_foregroundLogger == null)
            {
                _foregroundLogger = new SensorLogger("fg");
                _foregroundLogger.Start();
            }
        }

        private void ApplyDisplayRequest()
        {
            if (DisplayBox.IsChecked == true && _displayRequest == null)
            {
                _displayRequest = new DisplayRequest();
                _displayRequest.RequestActive();
            }
        }

        private void StartA_Click(object sender, RoutedEventArgs e)
        {
            StartForeground();
            Note("mode A started");
            StatusText.Text = "A bezi: GPS + akcelerometr jen v procesu aplikace. Zamkni telefon / zmackni Win a po case se vrat.";
        }

        private void StartB_Click(object sender, RoutedEventArgs e)
        {
            StartForeground();
            Note("mode B started (audio keep-alive)");
            _audioStarted = false;
            _startRetries = 0;
            if (_startRetryTimer == null)
            {
                _startRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _startRetryTimer.Tick += StartRetryTimer_Tick;
            }

            _startRetryTimer.Start();
            StatusText.Text = "B: spoustim audio task, cekam na odpoved...";
        }

        private void StartRetryTimer_Tick(object sender, object e)
        {
            if (_audioStarted || ++_startRetries > 20)
            {
                _startRetryTimer.Stop();
                if (!_audioStarted)
                {
                    StatusText.Text = "B: audio task neodpovedel (zadny 'started' za 10 s).";
                }

                return;
            }

            try
            {
                var data = new ValueSet();
                data["cmd"] = "start";
                BackgroundMediaPlayer.SendMessageToBackground(data);
            }
            catch (Exception ex)
            {
                StatusText.Text = "B: odeslani zpravy selhalo: " + ex.Message;
            }
        }

        private async void BackgroundMediaPlayer_MessageReceivedFromBackground(object sender, MediaPlayerDataReceivedEventArgs e)
        {
            object status;
            if (e.Data.TryGetValue("status", out status) && "started".Equals(status))
            {
                _audioStarted = true;
                await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
                    StatusText.Text = "B bezi: audio task prehrava ticho a loguje do audio.log. Zamkni telefon / zmackni Win.");
            }
        }

        private async void StartC_Click(object sender, RoutedEventArgs e)
        {
            StartForeground();
            Note("mode C started (DeviceUseTrigger)");
            try
            {
                var access = await BackgroundExecutionManager.RequestAccessAsync();
                Note("BackgroundExecutionManager.RequestAccessAsync = " + access);
                UnregisterTasks();

                var builder = new BackgroundTaskBuilder { Name = "SensorTask", TaskEntryPoint = "BgTasks.SensorTask" };
                _deviceUseTrigger = new DeviceUseTrigger();
                builder.SetTrigger(_deviceUseTrigger);
                builder.Register();

                // RequestAsync needs a device id; for a phone sensor it is not documented which one, so try an empty string
                // and then every enumerated device that looks like an accelerometer. Every attempt goes to the log.
                var candidates = new List<string> { string.Empty };
                try
                {
                    foreach (var device in await DeviceInformation.FindAllAsync())
                    {
                        if (device.Name != null && device.Name.IndexOf("accel", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Note("device found: " + device.Name + " id=" + device.Id);
                            candidates.Add(device.Id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Note("device enumeration failed: " + ex.Message);
                }

                DeviceTriggerResult result = DeviceTriggerResult.DeniedBySystem;
                foreach (var id in candidates)
                {
                    try
                    {
                        result = await _deviceUseTrigger.RequestAsync(id);
                        Note("DeviceUseTrigger.RequestAsync(\"" + id + "\") = " + result);
                        if (result == DeviceTriggerResult.Allowed)
                        {
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Note("DeviceUseTrigger.RequestAsync(\"" + id + "\") threw " + ex.GetType().Name + ": " + ex.Message);
                    }
                }

                StatusText.Text = "C: DeviceUseTrigger vysledek = " + result + ". Zamkni telefon / zmackni Win.";
            }
            catch (Exception ex)
            {
                Note("mode C failed: " + ex.GetType().Name + ": " + ex.Message);
                StatusText.Text = "C selhal: " + ex.Message;
            }
        }

        private async void Stop_Click(object sender, RoutedEventArgs e)
        {
            if (_startRetryTimer != null)
            {
                _startRetryTimer.Stop();
            }

            try
            {
                var data = new ValueSet();
                data["cmd"] = "stop";
                BackgroundMediaPlayer.SendMessageToBackground(data);
            }
            catch (Exception)
            {
            }

            UnregisterTasks();
            if (_displayRequest != null)
            {
                _displayRequest.RequestRelease();
                _displayRequest = null;
            }

            if (_foregroundLogger != null)
            {
                await _foregroundLogger.StopAsync();
                _foregroundLogger = null;
            }

            await Task.Delay(1500);
            try
            {
                BackgroundMediaPlayer.Shutdown();
            }
            catch (Exception)
            {
            }

            StatusText.Text = "Zastaveno.";
        }

        private static void UnregisterTasks()
        {
            foreach (var task in BackgroundTaskRegistration.AllTasks)
            {
                task.Value.Unregister(true);
            }
        }

        private async void Clear_Click(object sender, RoutedEventArgs e)
        {
            foreach (var name in new[] { "fg", "audio", "duse" })
            {
                var item = await GetLogFileAsync(name);
                if (item != null)
                {
                    try
                    {
                        await item.DeleteAsync();
                    }
                    catch (Exception ex)
                    {
                        StatusText.Text = "Nelze smazat " + name + ".log: " + ex.Message;
                    }
                }
            }

            ResultText.Text = string.Empty;
            StatusText.Text = "Logy smazany (zastav bezici testy pred dalsim merenim).";
        }

        private async void Result_Click(object sender, RoutedEventArgs e)
        {
            var text = new StringBuilder();
            foreach (var name in new[] { "fg", "audio", "duse" })
            {
                text.Append(await SummarizeAsync(name));
            }

            ResultText.Text = text.Length == 0 ? "Zadne logy." : text.ToString();
        }

        private static async Task<StorageFile> GetLogFileAsync(string name)
        {
            try
            {
                return await ApplicationData.Current.LocalFolder.GetFileAsync(name + ".log");
            }
            catch (System.IO.FileNotFoundException)
            {
                return null;
            }
        }

        private static async Task<string> SummarizeAsync(string name)
        {
            var item = await GetLogFileAsync(name);
            if (item == null)
            {
                return string.Empty;
            }

            string content;
            try
            {
                content = await FileIO.ReadTextAsync(item);
            }
            catch (Exception ex)
            {
                return "== " + name + ": " + ex.Message + "\n\n";
            }

            var ticks = new List<DateTime>();
            var fixes = new List<DateTime>();
            var notes = new List<string>();
            long firstAcc = -1, lastAcc = 0;
            foreach (var line in content.Split('\n'))
            {
                if (line.Length < 28)
                {
                    continue;
                }

                DateTime time;
                if (!DateTime.TryParseExact(line.Substring(0, 24), "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out time))
                {
                    continue;
                }

                var kind = line[25];
                if (kind == 'T')
                {
                    ticks.Add(time);
                    var accIndex = line.IndexOf("acc=", StringComparison.Ordinal);
                    long acc;
                    if (accIndex > 0 && long.TryParse(line.Substring(accIndex + 4).Trim(), out acc))
                    {
                        if (firstAcc < 0)
                        {
                            firstAcc = acc;
                        }

                        lastAcc = acc;
                    }
                }
                else if (kind == 'G')
                {
                    fixes.Add(time);
                }
                else if (kind == 'N')
                {
                    notes.Add(line.Substring(11, 13) + " " + line.Substring(27).Trim());
                }
            }

            var sb = new StringBuilder();
            sb.Append("== ").Append(name).Append(" ==\n");
            if (ticks.Count > 1)
            {
                var span = (ticks[ticks.Count - 1] - ticks[0]).TotalSeconds;
                sb.AppendFormat(CultureInfo.InvariantCulture, "beh: {0:HH:mm:ss} - {1:HH:mm:ss} UTC, {2} tiku za {3:0} s\n", ticks[0], ticks[ticks.Count - 1], ticks.Count, span);
                sb.AppendFormat(CultureInfo.InvariantCulture, "akcelerometr: {0:0.0} Hz v prumeru\n", span > 0 ? (lastAcc - firstAcc) / span : 0);
                AppendGaps(sb, "mezery tiku (proces spal)", ticks, 2.5);
            }

            sb.AppendFormat(CultureInfo.InvariantCulture, "GPS fixu: {0}\n", fixes.Count);
            if (fixes.Count > 1)
            {
                AppendGaps(sb, "mezery mezi GPS fixy", fixes, 3.0);
            }

            if (notes.Count > 0)
            {
                sb.Append("poznamky:\n");
                var from = Math.Max(0, notes.Count - 25);
                for (var i = from; i < notes.Count; i++)
                {
                    sb.Append("  ").Append(notes[i]).Append('\n');
                }
            }

            sb.Append('\n');
            return sb.ToString();
        }

        private static void AppendGaps(StringBuilder sb, string title, List<DateTime> times, double thresholdSeconds)
        {
            var gaps = new List<string>();
            double max = 0;
            for (var i = 1; i < times.Count; i++)
            {
                var gap = (times[i] - times[i - 1]).TotalSeconds;
                max = Math.Max(max, gap);
                if (gap > thresholdSeconds)
                {
                    gaps.Add(string.Format(CultureInfo.InvariantCulture, "  {0:HH:mm:ss} -> {1:HH:mm:ss} ({2:0.0} s)", times[i - 1], times[i], gap));
                }
            }

            sb.AppendFormat(CultureInfo.InvariantCulture, "{0}: {1}, nejvetsi {2:0.0} s\n", title, gaps.Count, max);
            for (var i = 0; i < gaps.Count && i < 8; i++)
            {
                sb.Append(gaps[i]).Append('\n');
            }
        }
    }
}
