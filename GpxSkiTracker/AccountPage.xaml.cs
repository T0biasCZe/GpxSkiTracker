using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using GpxSkiTracker.Controls;
using GpxSkiTracker.Slopes;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Tasks;

namespace GpxSkiTracker
{
    /// <summary>
    /// Účet Slopes (docs\ui\ACCOUNT-PLAN.md 2): signed out it walks through e-mail -> password (or the way to a password for a Google / Apple
    /// account, or "no account"), with the reset of the password by the e-mailed link; signed in it shows the profile, location sharing and friends.
    /// </summary>
    public partial class AccountPage : PhoneApplicationPage
    {
        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private bool _busy;
        private string _email;

        public AccountPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            SlopesAccount.Changed += Account_Changed;
            SlopesSync.StateChanged += Sync_StateChanged;
            if (SlopesAccount.IsSignedIn)
            {
                ShowSignedIn();
                var ignored = RefreshSignedInAsync();
            }
            else
            {
                var profile = SlopesAccount.Profile;
                if (string.IsNullOrEmpty(EmailBox.Text) && profile != null) EmailBox.Text = profile.Email ?? string.Empty;
                if (SlopesAccount.Expired) ShowMessage("Přihlášení ke Slopes vypršelo, přihlas se znovu.");
                ShowStep(EmailStep);
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            SlopesAccount.Changed -= Account_Changed;
            SlopesSync.StateChanged -= Sync_StateChanged;
            _popover.Close();
            base.OnNavigatedFrom(e);
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_popover.IsOpen) { _popover.Close(); e.Cancel = true; return; }
            if (!SlopesAccount.IsSignedIn && EmailStep.Visibility != Visibility.Visible)
            {
                ShowStep(EmailStep);
                HideMessage();
                e.Cancel = true;
                return;
            }
            base.OnBackKeyPress(e);
        }

        private void Account_Changed(object sender, EventArgs e)
        {
            if (SlopesAccount.IsSignedIn) ShowSignedIn();
            else ShowStep(EmailStep);
        }

        // ---- steps ----

        private void ShowStep(FrameworkElement step)
        {
            foreach (var s in new FrameworkElement[] { EmailStep, PasswordStep, NoPasswordStep, NoAccountStep, ResetStep, SignedInPanel })
            {
                s.Visibility = s == step ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void EmailBox_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Continue_Click(sender, null);
        }

        private void PasswordBox_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SignIn_Click(sender, null);
        }

        private async void Continue_Click(object sender, RoutedEventArgs e)
        {
            var email = (EmailBox.Text ?? string.Empty).Trim();
            if (email.Length < 5 || !email.Contains("@") || !email.Contains("."))
            {
                ShowMessage("Zadej e-mail, se kterým jsi ve Slopes.");
                return;
            }

            _email = email;
            await RunAsync(async () =>
            {
                var check = await SlopesAccount.EmailCheckAsync(email);
                HideMessage();
                if (check.HasPassword)
                {
                    PasswordEmail.Text = email;
                    PasswordBox.Password = string.Empty;
                    ShowStep(PasswordStep);
                    PasswordBox.Focus();
                }
                else if (check.Exists)
                {
                    var how = check.HasGoogle && check.HasApple ? "Google nebo Apple" : check.HasGoogle ? "Google" : "Apple";
                    NoPasswordText.Text = "Účet " + email + " se přihlašuje přes " + how + ", to tady nejde. Můžeš si k němu ale nastavit heslo: "
                        + "pošlu ti e-mail s odkazem, odkaz pak zkopíruješ sem. (U účtu přes " + how + " to Slopes nemusí dovolit.)";
                    ShowStep(NoPasswordStep);
                }
                else
                {
                    NoAccountText.Text = "Účet s e-mailem " + email + " ve Slopes není. Založ si ho v aplikaci Slopes nebo na my.getslopes.com, pak se sem vrať.";
                    ShowStep(NoAccountStep);
                }
            });
        }

        private async void SignIn_Click(object sender, RoutedEventArgs e)
        {
            var password = PasswordBox.Password;
            if (string.IsNullOrEmpty(password)) { ShowMessage("Zadej heslo."); return; }
            await RunAsync(async () =>
            {
                await SlopesAccount.SignInAsync(_email, password);
                PasswordBox.Password = string.Empty;
                HideMessage();
                ShowSignedIn();
                await RefreshSignedInAsync();
            });
        }

        private async void Forgot_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_email)) { ShowStep(EmailStep); return; }
            await RunAsync(async () =>
            {
                await SlopesAccount.ForgotAsync(_email);
                ResetText.Text = "Poslal jsem e-mail na " + _email + ". Otevři v něm odkaz pro nastavení hesla, zkopíruj celou jeho adresu "
                    + "a vlož ji sem (stačí i jen kód z ní). Pak zadej nové heslo.";
                ResetLinkBox.Text = string.Empty;
                NewPasswordBox.Password = NewPasswordBox2.Password = string.Empty;
                HideMessage();
                ShowStep(ResetStep);
            });
        }

        private async void Reset_Click(object sender, RoutedEventArgs e)
        {
            var link = ResetLinkBox.Text;
            var p1 = NewPasswordBox.Password;
            if (string.IsNullOrEmpty(SlopesAccount.TokenFromLink(link))) { ShowMessage("Vlož odkaz z e-mailu."); return; }
            if (p1.Length < 6) { ShowMessage("Heslo musí mít aspoň 6 znaků."); return; }
            if (p1 != NewPasswordBox2.Password) { ShowMessage("Hesla se neshodují."); return; }
            await RunAsync(async () =>
            {
                await SlopesAccount.ResetPasswordAsync(_email, link, p1);
                NewPasswordBox.Password = NewPasswordBox2.Password = string.Empty;
                ShowMessage("Heslo je nastavené, jsi přihlášený.");
                ShowSignedIn();
                await RefreshSignedInAsync();
            });
        }

        private void OtherEmail_Click(object sender, RoutedEventArgs e)
        {
            HideMessage();
            ShowStep(EmailStep);
        }

        private void OpenWeb_Click(object sender, RoutedEventArgs e)
        {
            try { new WebBrowserTask { Uri = new Uri("https://my.getslopes.com/") }.Show(); }
            catch { }
        }

        // ---- signed in ----

        private void ShowSignedIn()
        {
            ShowStep(SignedInPanel);
            var p = SlopesAccount.Profile;
            ProfileName.Text = p != null ? p.DisplayName : "účet Slopes";
            ProfileEmail.Text = p != null ? (p.Email ?? string.Empty) : string.Empty;
            AvatarInitials.Text = Initials(ProfileName.Text);
            if (p != null && !string.IsNullOrEmpty(p.AvatarUrl))
            {
                try
                {
                    AvatarBrush.ImageSource = new BitmapImage(new Uri(p.AvatarUrl, UriKind.Absolute));
                    AvatarEllipse.Visibility = Visibility.Visible;
                }
                catch { AvatarEllipse.Visibility = Visibility.Collapsed; }
            }
            else
            {
                AvatarEllipse.Visibility = Visibility.Collapsed;
            }
            ShareRow.IsOn = SlopesAccount.LocationShare;
            ShowSync();
        }

        // ---- synchronization of days (download and upload) ----

        private bool _loadingSync;

        private void ShowSync()
        {
            _loadingSync = true;
            try
            {
                DownloadRow.IsOn = SlopesSyncSettings.Download;
                UploadRow.IsOn = SlopesSyncSettings.Upload;
                SkiRow.IsOn = SlopesSyncSettings.Ski;
                TouringRow.IsOn = SlopesSyncSettings.Touring;
                OtherRow.IsOn = SlopesSyncSettings.Other;
            }
            finally { _loadingSync = false; }
            Sync_StateChanged(null, EventArgs.Empty);
        }

        private void Sync_Toggled(object sender, EventArgs e)
        {
            if (_loadingSync) return;
            var row = (ToggleRow)sender;
            if (row == DownloadRow) SlopesSyncSettings.Download = row.IsOn;
            else if (row == UploadRow) SlopesSyncSettings.Upload = row.IsOn;
            else if (row == SkiRow) SlopesSyncSettings.Ski = row.IsOn;
            else if (row == TouringRow) SlopesSyncSettings.Touring = row.IsOn;
            else if (row == OtherRow) SlopesSyncSettings.Other = row.IsOn;
        }

        private void Sync_StateChanged(object sender, EventArgs e)
        {
            var running = SlopesSync.IsRunning;
            SyncNowButton.IsEnabled = !running;
            SyncProgress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            SyncProgress.IsIndeterminate = running && SlopesSync.Progress < 0;
            if (running && SlopesSync.Progress >= 0) SyncProgress.Value = SlopesSync.Progress * 100;
            var last = SlopesSyncSettings.LastSyncUtc;
            if (!string.IsNullOrEmpty(SlopesSync.Status)) SyncStatusText.Text = SlopesSync.Status;
            else SyncStatusText.Text = last == DateTime.MinValue ? "Zatím se nesynchronizovalo."
                : "Naposledy: " + last.ToLocalTime().ToString("d. M. H:mm", new System.Globalization.CultureInfo("cs-CZ"));
        }

        private async void SyncNow_Click(object sender, RoutedEventArgs e)
        {
            await SlopesSync.DownloadAsync();
        }

        private async Task RefreshSignedInAsync()
        {
            try { await SlopesAccount.RefreshProfileAsync(); }
            catch (SlopesException ex) { if (ex.Status == 401) { ShowMessage(ex.Message); return; } }
            catch { }

            try
            {
                var friends = await SlopesAccount.GetFriendsAsync();
                FriendsList.Children.Clear();
                foreach (var f in friends)
                {
                    FriendsList.Children.Add(new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(f.Name) ? f.Label : f.Name,
                        Style = (Style)Application.Current.Resources["GstBodyText"],
                        Margin = new Thickness(0, 4, 0, 4)
                    });
                }
                FriendsHint.Text = friends.Count == 0
                    ? "Zatím žádní přátelé. Přidáš si je v aplikaci Slopes nebo na my.getslopes.com."
                    : "Další přátele si přidáš v aplikaci Slopes nebo na my.getslopes.com.";
            }
            catch (Exception ex)
            {
                FriendsHint.Text = "Seznam přátel se nepodařilo načíst: " + ex.Message;
            }
        }

        private async void Share_Toggled(object sender, EventArgs e)
        {
            var on = ShareRow.IsOn;
            await RunAsync(async () =>
            {
                try
                {
                    if (!on) await SlopesBeacon.ClearAsync();
                    await SlopesAccount.SetLocationShareAsync(on);
                    if (!on) SlopesBeacon.Forget();
                    ShowMessage(on ? "Sdílení polohy je zapnuté. Začne s dalším záznamem ve středisku." : "Sdílení polohy je vypnuté.");
                }
                finally
                {
                    ShareRow.IsOn = SlopesAccount.LocationShare;
                }
            });
        }

        private void SignOut_Click(object sender, RoutedEventArgs e)
        {
            _popover.Show(LayoutRoot, (FrameworkElement)sender, "Odhlásit se ze Slopes? Sdílení polohy se vypne.", "odhlásit", async () =>
            {
                await RunAsync(async () =>
                {
                    try { await SlopesBeacon.ClearAsync(); } catch { }
                    SlopesAccount.SignOut();
                    SlopesBeacon.Forget();
                    _email = null;
                    HideMessage();
                    ShowStep(EmailStep);
                });
            });
        }

        // ---- helpers ----

        private async Task RunAsync(Func<Task> work)
        {
            if (_busy) return;
            _busy = true;
            Busy.IsIndeterminate = true;
            Busy.Visibility = Visibility.Visible;
            try
            {
                await work();
            }
            catch (Exception ex)
            {
                ShowMessage(ex.Message);
            }
            finally
            {
                _busy = false;
                Busy.IsIndeterminate = false;
                Busy.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowMessage(string text)
        {
            MessageText.Text = text;
            MessageBorder.Visibility = Visibility.Visible;
        }

        private void HideMessage()
        {
            MessageBorder.Visibility = Visibility.Collapsed;
        }

        private static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var s = parts[0].Substring(0, 1);
            if (parts.Length > 1) s += parts[parts.Length - 1].Substring(0, 1);
            return s.ToUpperInvariant();
        }
    }
}
