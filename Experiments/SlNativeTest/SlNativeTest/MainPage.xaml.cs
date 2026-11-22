using System;
using System.Text;
using System.Windows;
using Microsoft.Phone.Controls;

namespace SlNativeTest
{
    // Each native component links one set of libraries and is loaded in its own DLL, so a missing system DLL only breaks
    // that component and the others still report.
    public partial class MainPage : PhoneApplicationPage
    {
        public MainPage()
        {
            InitializeComponent();
        }

        private void Run_Click(object sender, RoutedEventArgs e)
        {
            var text = new StringBuilder();
            Append(text, "1. Direct3D 11 (control)", () => new ProbeD3D.Probe().Run());
            Append(text, "2. DirectWrite", () => new ProbeDWrite.Probe().Run());
            Append(text, "3. Direct2D + DirectWrite + readback", () => new ProbeD2D.Probe().Run());
            Append(text, "4. HLSL compiler (d3dcompiler)", () => new ProbeCompiler.Probe().Run());
            ResultText.Text = text.ToString();
        }

        private void Hybrid_Click(object sender, RoutedEventArgs e)
        {
            NavigationService.Navigate(new Uri("/HybridPage.xaml", UriKind.Relative));
        }

        private static void Append(StringBuilder text, string title, Func<string> probe)
        {
            text.Append("== ").Append(title).Append(" ==\n");
            Log("== " + title + " ==");
            string result;
            try
            {
                result = probe();
            }
            catch (Exception ex)
            {
                result = "EXCEPTION " + ex.GetType().Name + ": " + ex.Message + "\n";
            }

            text.Append(result);
            foreach (var line in result.Split('\n'))
            {
                if (line.Length > 0)
                {
                    Log(line);
                }
            }

            text.Append('\n');
        }

        // Goes to the Output window of Visual Studio while the app is deployed and debugged over USB.
        private static void Log(string line)
        {
            System.Diagnostics.Debug.WriteLine("[SlNativeTest] " + line);
        }
    }
}
