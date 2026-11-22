using System;
using System.Diagnostics;
using System.IO.IsolatedStorage;

namespace GpxSkiTracker.Accel
{
    // Persists AccelSettings in the application settings of isolated storage.
    public static class AccelSettingsStore
    {
        private const string EnabledKey = "accel.enabled";
        private const string InputRateKey = "accel.inputRateHz";
        private const string OutputRateKey = "accel.outputRateHz";
        private const string FilterKey = "accel.filter";
        private const string StdDevKey = "accel.storeStdDev";
        private const string GyroKey = "accel.recordGyro";
        private const string DebugGraphKey = "accel.debugGraph";

        public static AccelSettings Load()
        {
            var settings = new AccelSettings();
            try
            {
                var store = IsolatedStorageSettings.ApplicationSettings;
                bool enabled;
                int inputRate;
                double outputRate;
                int filter;
                bool stdDev;
                bool gyro;

                if (store.TryGetValue(EnabledKey, out enabled))
                {
                    settings.Enabled = enabled;
                }

                if (store.TryGetValue(InputRateKey, out inputRate))
                {
                    settings.InputRateHz = inputRate;
                }

                if (store.TryGetValue(OutputRateKey, out outputRate))
                {
                    settings.OutputRateHz = outputRate;
                }

                if (store.TryGetValue(FilterKey, out filter))
                {
                    settings.Filter = (AccelFilter)filter;
                }

                if (store.TryGetValue(StdDevKey, out stdDev))
                {
                    settings.StoreStdDev = stdDev;
                }

                if (store.TryGetValue(GyroKey, out gyro))
                {
                    settings.RecordGyro = gyro;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelSettingsStore.Load failed: " + ex.Message);
            }

            settings.Normalize();
            return settings;
        }

        // Debug graph of the last two minutes of acceleration at the bottom of the main page.
        public static bool LoadDebugGraph()
        {
            try
            {
                bool enabled;
                return IsolatedStorageSettings.ApplicationSettings.TryGetValue(DebugGraphKey, out enabled) && enabled;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelSettingsStore.LoadDebugGraph failed: " + ex.Message);
                return false;
            }
        }

        public static void SaveDebugGraph(bool enabled)
        {
            try
            {
                var store = IsolatedStorageSettings.ApplicationSettings;
                store[DebugGraphKey] = enabled;
                store.Save();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelSettingsStore.SaveDebugGraph failed: " + ex.Message);
            }
        }

        public static void Save(AccelSettings settings)
        {
            try
            {
                var store = IsolatedStorageSettings.ApplicationSettings;
                store[EnabledKey] = settings.Enabled;
                store[InputRateKey] = settings.InputRateHz;
                store[OutputRateKey] = settings.OutputRateHz;
                store[FilterKey] = (int)settings.Filter;
                store[StdDevKey] = settings.StoreStdDev;
                store[GyroKey] = settings.RecordGyro;
                store.Save();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelSettingsStore.Save failed: " + ex.Message);
            }
        }
    }
}
