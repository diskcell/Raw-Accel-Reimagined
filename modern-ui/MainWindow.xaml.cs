using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using IOPath = System.IO.Path;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using MessageBox = RawAccelModern.AppDialog;

namespace RawAccelModern
{
    public partial class MainWindow : Window
    {
        internal bool IsPortugueseLanguage { get { return currentLanguage == Localization.PortugueseLanguage; } }
        private string rootDirectory;
        private string settingsPath;
        private JObject settings;
        private bool loading;
        private int displayDpi = 800;
        private int pollRate = 1000;
        private HwndSource windowSource;
        private byte[] rawInputBuffer;
        private GCHandle rawInputBufferHandle;
        private readonly DriverClient driverClient;
        private long lastRawTimestamp;
        private IntPtr lastPollingDevice;
        private int pollingIntervalCount;
        private double pollingIntervalTotal;
        private int? measuredPollingRate;
        private long lastMarkerTimestamp;
        private double smoothedOutputSpeed;
        private double smoothedInputSpeed;
        private bool hasSmoothedSpeed;
        private List<double> displayedCurve = new List<double>();
        private double chartPlotLeft;
        private double chartPlotTop;
        private double chartPlotWidth;
        private double chartPlotHeight;
        private double chartYMin;
        private double chartYMax;
        private double chartXMax = 40.0;
        private double manualLutChartInputMaximum;
        private double lastMarkerInputSpeed;
        private double lastMarkerRatio;
        private bool hasMouseMarker;
        private Ellipse mouseMarker;
        private Line mouseGuide;
        private Border mouseMarkerLabel;
        private WinForms.NotifyIcon trayIcon;
        private WinForms.ToolStripMenuItem trayProfilesItem;
        private GlobalHotkeyService globalHotkey;
        private bool globalHotkeyEnabled;
        private int globalHotkeyDigit = 1;
        private bool quickProfileSwitchInProgress;
        private WinForms.ToolStripMenuItem trayOpenItem;
        private WinForms.ToolStripMenuItem trayExitItem;
        private bool allowApplicationExit;
        private bool trayMessageShown;
        private WindowState stateBeforeTray = WindowState.Maximized;
        private string currentLanguage = Localization.DefaultLanguage;
        private bool changingLanguage;
        private bool autoCheckUpdates = true;
        private bool updateCheckRunning;
        private string whatsNewReleaseUrl;
        private string currentTheme = ThemeManager.DefaultThemeKey;
        private readonly HashSet<string> ignoredDeviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int lastMouseDx;
        private int lastMouseDy;
        private string activeCurveHandle;
        private Point curveDragStart;
        private double curveDragStartValue;
        private double curveDragStartSecondaryValue;
        private int lastCurveDragRenderTick;
        private readonly List<Point> lutWorkingPoints = new List<Point>();
        private int activeLutPointIndex = -1;
        private int selectedLutPointIndex = -1;
        private Point lutDragStartValue;
        private const int InitialRawInputBufferSize = 128;
        private const double DefaultChartInputMaximum = 40.0;
        private const double MinimumLutChartInputMaximum = 80.0;
        private const double MinimumLutPointGap = 0.001;
        private const int MaximumLutPoints = 64;
        private static readonly double[] LutChartZoomSteps = { 10, 20, 40, 80, 100, 150, 200, 300, 500, 1000 };
        private readonly Stack<List<Point>> lutUndoHistory = new Stack<List<Point>>();
        private readonly Stack<List<Point>> lutRedoHistory = new Stack<List<Point>>();

        private const int WM_INPUT = 0x00FF;
        private const uint RID_INPUT = 0x10000003;
        private const uint RIM_TYPEMOUSE = 0;
        private const uint RIDEV_INPUTSINK = 0x00000100;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        private sealed class DetectedMouseDevice
        {
            public string DisplayName;
            public string HardwareId;
            public string DevicePath;
            public bool HasSpecificConfiguration;
            public string ConfiguredProfile;
            public bool IsIgnored;
        }

        private sealed class DeviceAssociationContext
        {
            public DetectedMouseDevice Device;
            public ComboBox ProfileSelector;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr rawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimumWorkingSetSize, IntPtr maximumWorkingSetSize);

        public MainWindow()
        {
            InitializeComponent();
            InitializeAdditionalCurveEditors();
            AppVersionText.Text = "v" + UpdateService.CurrentVersionText;
            InitializeTrayIcon();
            rootDirectory = FindRootDirectory();
            settingsPath = IOPath.Combine(rootDirectory, "settings.json");
            driverClient = new DriverClient(rootDirectory, settingsPath, T);
            string exampleSettingsPath = IOPath.Combine(rootDirectory, "settings.example.json");
            if (!File.Exists(settingsPath) && File.Exists(exampleSettingsPath))
                File.Copy(exampleSettingsPath, settingsPath);
            Loaded += MainWindow_Loaded;
        }

        private void InitializeTrayIcon()
        {
            trayIcon = new WinForms.NotifyIcon();
            try
            {
                trayIcon.Icon = Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            }
            catch
            {
                trayIcon.Icon = Drawing.SystemIcons.Application;
            }
            trayIcon.Text = "Raw Accel Reimagined";
            trayIcon.Visible = true;

            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();
            trayOpenItem = new WinForms.ToolStripMenuItem("Open");
            trayOpenItem.Font = new Drawing.Font(trayOpenItem.Font, Drawing.FontStyle.Bold);
            trayOpenItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShowFromTray)); };
            trayProfilesItem = new WinForms.ToolStripMenuItem("Quick profile switch");
            menu.Opening += delegate
            {
                List<string> names = TrayProfileNames();
                trayProfilesItem.Enabled = !quickProfileSwitchInProgress && names.Count > 0;
                if (trayProfilesItem.Enabled) RefreshTrayProfiles(names);
            };
            trayExitItem = new WinForms.ToolStripMenuItem("Close (disable acceleration)");
            trayExitItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitFromTray)); };
            menu.Items.Add(trayOpenItem);
            menu.Items.Add(trayProfilesItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(trayExitItem);
            trayIcon.ContextMenuStrip = menu;
            trayIcon.MouseDoubleClick += delegate(object sender, WinForms.MouseEventArgs args)
            {
                if (args.Button == WinForms.MouseButtons.Left)
                    Dispatcher.BeginInvoke(new Action(ShowFromTray));
            };
        }

        private List<string> TrayProfileNames()
        {
            JArray profiles = settings == null ? null : settings["profiles"] as JArray;
            if (profiles == null) return new List<string>();
            return profiles.OfType<JObject>().Select(profile => (string)profile["name"])
                .Where(name => !String.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void RefreshTrayProfiles(List<string> names)
        {
            string active = ReadTrayActiveProfile();
            UpdateTrayProfileTooltip(active);
            foreach (WinForms.ToolStripItem item in trayProfilesItem.DropDownItems.Cast<WinForms.ToolStripItem>().ToArray())
                item.Dispose();
            trayProfilesItem.DropDownItems.Clear();
            foreach (string name in names)
            {
                string profileName = name;
                WinForms.ToolStripMenuItem item = new WinForms.ToolStripMenuItem(name.Replace("&", "&&"))
                {
                    Checked = String.Equals(active, name, StringComparison.OrdinalIgnoreCase)
                };
                item.Click += delegate { Dispatcher.BeginInvoke(new Action(async () => await SwitchTrayProfileAsync(profileName))); };
                trayProfilesItem.DropDownItems.Add(item);
            }
        }

        private static string ReadTrayActiveProfile(bool includeDisabled = false)
        {
            try { return DriverClient.GetActiveDefaultProfileName(includeDisabled); }
            catch (Exception) { return null; }
        }

        private void UpdateTrayProfileTooltip(string active)
        {
            if (trayIcon == null) return;
            string tooltip = String.IsNullOrEmpty(active) ? "Raw Accel Reimagined" : T("Active default profile:") + " " + active;
            // WinForms NotifyIcon on .NET Framework limits the tooltip to 63 characters.
            trayIcon.Text = tooltip.Length <= 63 ? tooltip : tooltip.Substring(0, 62) + "…";
        }

        private async Task SwitchTrayProfileAsync(string name)
        {
            if (quickProfileSwitchInProgress || allowApplicationExit || globalHotkey == null || !globalHotkey.CanSwitchProfiles ||
                !TrayProfileNames().Contains(name)) return;

            quickProfileSwitchInProgress = true;
            try
            {
                JObject applied = await driverClient.SwitchDefaultProfileAsync(name, WriterBusyMessage,
                    T("The original engine rejected the configuration."), T("writer.exe returned code {0}."));
                string editing = ProfileBox.SelectedItem as string;
                settings = applied;
                loading = true;
                try
                {
                    int selected = PopulateProfileSelector(editing);
                    if (!String.Equals(editing, ProfileBox.SelectedItem as string, StringComparison.Ordinal)) LoadProfile(selected);
                }
                finally { loading = false; }
                UpdateManagedProfileSource();
                UpdateProfileAssignmentNotice();
                SetAdvancedDriverStatus("Default profile switched", true);
                UpdateTrayProfileTooltip(ReadTrayActiveProfile());
                trayIcon.BalloonTipTitle = "Raw Accel Reimagined";
                trayIcon.BalloonTipText = String.Format(T("Default profile set to \"{0}\"."), name);
                trayIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
                trayIcon.ShowBalloonTip(2000);
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Could not switch the default profile.", false);
                trayIcon.BalloonTipTitle = T("Could not switch the default profile.");
                trayIcon.BalloonTipText = ProfileErrorMessage(ex);
                trayIcon.BalloonTipIcon = WinForms.ToolTipIcon.Warning;
                trayIcon.ShowBalloonTip(3000);
            }
            finally { quickProfileSwitchInProgress = false; }
        }

        private string FindRootDirectory()
        {
            DirectoryInfo current = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(IOPath.Combine(current.FullName, "writer.exe")) &&
                    (File.Exists(IOPath.Combine(current.FullName, "settings.json")) ||
                     File.Exists(IOPath.Combine(current.FullName, "settings.example.json"))))
                    return current.FullName;
                current = current.Parent;
            }
            return new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory).FullName;
        }

        private string T(string english)
        {
            return Localization.Translate(english, currentLanguage);
        }

        private void HelpInfo_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string key = button == null ? String.Empty : Convert.ToString(button.Tag);
            string message = Localization.GetHelpText(key, currentLanguage);
            string title = (currentLanguage == "pt-BR" ? "Sobre " : "About ") + T(key);
            MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void TranslateVisualTree(DependencyObject element)
        {
            if (element == null) return;
            TextBlock textBlock = element as TextBlock;
            if (textBlock != null) textBlock.Text = T(textBlock.Text);
            ContentControl contentControl = element as ContentControl;
            if (contentControl != null && contentControl.Content is string)
                contentControl.Content = T((string)contentControl.Content);
            foreach (object child in LogicalTreeHelper.GetChildren(element))
            {
                DependencyObject dependencyChild = child as DependencyObject;
                if (dependencyChild != null) TranslateVisualTree(dependencyChild);
            }
        }

        private void ApplyLanguage()
        {
            TranslateVisualTree(this);
            System.Windows.Automation.AutomationProperties.SetName(HotkeyCombinationBox, T("Global shortcut combination"));
            GenerateDiagnosticsButton.Content = DiagnosticText("Generate diagnostic report");
            CopyDiagnosticsButton.Content = DiagnosticText("Copy report");
            SaveDiagnosticsButton.Content = DiagnosticText("Save as .txt");
            UpdateVersionLabels();
            UpdateLastMoveText();
            if (ChartZoomInButton != null) ChartZoomInButton.ToolTip = T("Zoom In");
            if (ChartZoomOutButton != null) ChartZoomOutButton.ToolTip = T("Zoom Out");
            if (trayOpenItem != null) trayOpenItem.Text = currentLanguage == "pt-BR" ? "Abrir" : "Open";
            if (trayProfilesItem != null) trayProfilesItem.Text = T("Quick profile switch");
            if (trayExitItem != null) trayExitItem.Text = currentLanguage == "pt-BR" ? "Fechar (desativar aceleração)" : "Close (disable acceleration)";
            DrawChart();
            UpdateCurveEditor();
            UpdateManagedProfileSource();
            if (IsLoaded && settings != null && DetectedDevicesPanel != null) RefreshConnectedDevices();
            UpdateThemeSelection();
            UpdateNavigationAppearance();
            UpdateProfileAssignmentNotice();
            DrawSmoothingPreview();
            DrawAxisPreview();
            UpdateHelpStatus();
        }

        private Color ThemeColor(string role)
        {
            return ThemeManager.GetColor(currentTheme, role);
        }

        private void SetThemeResource(string key, string role)
        {
            Resources[key] = new SolidColorBrush(ThemeColor(role));
        }

        private Brush ConvertThemeBrush(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            if (solid == null) return brush;
            string role = ThemeManager.ResolveThemeRole(currentTheme, solid.Color);
            if (String.IsNullOrEmpty(role)) return brush;
            Color target = ThemeColor(role);
            target.A = solid.Color.A;
            return new SolidColorBrush(target);
        }

        private void ApplyThemeToVisualTree(DependencyObject element)
        {
            if (element == null) return;
            FrameworkElement frameworkElement = element as FrameworkElement;
            if (frameworkElement != null && String.Equals(Convert.ToString(frameworkElement.Tag), "ThemePreview", StringComparison.Ordinal)) return;

            Control control = element as Control;
            if (control != null)
            {
                control.SetCurrentValue(Control.ForegroundProperty, ConvertThemeBrush(control.Foreground));
            }
            TextBlock text = element as TextBlock;
            if (text != null) text.SetCurrentValue(TextBlock.ForegroundProperty, ConvertThemeBrush(text.Foreground));
            Shape shape = element as Shape;
            if (shape != null)
            {
                shape.SetCurrentValue(Shape.FillProperty, ConvertThemeBrush(shape.Fill));
                shape.SetCurrentValue(Shape.StrokeProperty, ConvertThemeBrush(shape.Stroke));
            }

            int count = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++) ApplyThemeToVisualTree(VisualTreeHelper.GetChild(element, i));
        }

        private void ApplyTheme(string themeKey, bool savePreference)
        {
            currentTheme = ThemeManager.ResolveThemeKey(themeKey);
            SetThemeResource("BackgroundBrush", "Background");
            SetThemeResource("SurfaceBrush", "Surface");
            SetThemeResource("CardBrush", "Card");
            SetThemeResource("CardAltBrush", "Card");
            SetThemeResource("BorderBrush", "Border");
            SetThemeResource("MutedBrush", "Muted");
            SetThemeResource("AccentBrush", "Accent");
            SetThemeResource("TextBrush", "Text");
            SetThemeResource("ControlBrush", "Control");
            SetThemeResource("ControlBorderBrush", "Border");
            SetThemeResource("HoverBrush", "Hover");
            SetThemeResource("AccentHoverBrush", "AccentHover");
            SetThemeResource("AccentSoftBrush", "AccentSoft");
            SetThemeResource("ChromeBrush", "Chrome");
            SetThemeResource("ChartBrush", "Chart");
            SetThemeResource("GridBrush", "Grid");
            ApplyThemeToVisualTree(this);
            UpdateNavigationAppearance();
            UpdateThemeSelection();
            if (IsLoaded && settings != null) DrawChart();
            if (savePreference) SaveReimaginedPreferences();
        }

        private void ThemeChoice_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string key = button == null ? null : Convert.ToString(button.Tag);
            if (!String.IsNullOrEmpty(key)) ApplyTheme(key, true);
        }

        private void UpdateThemeSelection()
        {
            if (CurrentThemeText == null) return;
            ThemePalette palette = ThemeManager.GetPalette(currentTheme);
            CurrentThemeText.Text = (currentLanguage == "pt-BR" ? "Tema atual: " : "Current theme: ") + T(palette.DisplayName);
            Button[] buttons = { DarkBlueThemeButton, DarkThemeButton, LightThemeButton, MidnightThemeButton, EmeraldThemeButton };
            foreach (Button button in buttons)
            {
                if (button == null) continue;
                bool selected = String.Equals(Convert.ToString(button.Tag), currentTheme, StringComparison.OrdinalIgnoreCase);
                button.BorderThickness = selected ? new Thickness(2) : new Thickness(1);
                button.BorderBrush = new SolidColorBrush(selected ? ThemeColor("Accent") : ThemeColor("Border"));
            }
        }

        private void InitializeLanguageSelector()
        {
            changingLanguage = true;
            try
            {
                for (int i = 0; i < LanguageBox.Items.Count; i++)
                {
                    ComboBoxItem item = LanguageBox.Items[i] as ComboBoxItem;
                    if (item != null && String.Equals(Convert.ToString(item.Tag), currentLanguage, StringComparison.OrdinalIgnoreCase))
                    {
                        LanguageBox.SelectedIndex = i;
                        break;
                    }
                }
                if (LanguageBox.SelectedIndex < 0) LanguageBox.SelectedIndex = 0;
            }
            finally
            {
                changingLanguage = false;
            }
            ApplyLanguage();
        }

        private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (changingLanguage || LanguageBox.SelectedItem == null) return;
            ComboBoxItem item = LanguageBox.SelectedItem as ComboBoxItem;
            if (item == null) return;
            string language = Convert.ToString(item.Tag);
            if (String.IsNullOrEmpty(language)) return;
            language = Localization.NormalizeLanguage(language);
            if (language == currentLanguage) return;
            currentLanguage = language;
            SaveReimaginedPreferences();
            ApplyLanguage();
        }

        private void UpdateVersionLabels()
        {
            if (AppVersionText != null) AppVersionText.Text = "v" + UpdateService.CurrentVersionText;
            if (InstalledVersionText != null)
                InstalledVersionText.Text = (currentLanguage == "pt-BR" ? "Versão instalada: " : "Installed version: ") +
                    UpdateService.CurrentVersionText + (currentLanguage == "pt-BR" ? " • Canal estável" : " • Stable channel");
            UpdateHelpStatus();
        }

        private void UpdateHelpStatus()
        {
            if (HelpVersionBadge == null) return;
            string version = UpdateService.CurrentVersionText;
            string selectedProfile = ProfileBox == null || ProfileBox.SelectedItem == null
                ? "—"
                : Convert.ToString(ProfileBox.SelectedItem);
            string driverState = DriverStatus == null || String.IsNullOrWhiteSpace(DriverStatus.Text)
                ? T("Not tested")
                : DriverStatus.Text;

            HelpVersionBadge.Text = (currentLanguage == "pt-BR" ? "Versão " : "Version ") + version;
            HelpInstalledVersionText.Text = (currentLanguage == "pt-BR" ? "Versão instalada: " : "Installed version: ") + version;
            HelpSelectedProfileText.Text = (currentLanguage == "pt-BR" ? "Perfil selecionado: " : "Selected profile: ") + selectedProfile;
            HelpDriverStatusText.Text = (currentLanguage == "pt-BR" ? "Status do driver: " : "Driver status: ") + driverState;
        }

        private void AutoUpdateCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (AutoUpdateCheckBox == null) return;
            autoCheckUpdates = AutoUpdateCheckBox.IsChecked == true;
            if (IsLoaded && !String.IsNullOrEmpty(rootDirectory)) SaveReimaginedPreferences();
        }

        private async void CheckForUpdatesOnStartup()
        {
            if (!autoCheckUpdates) return;
            await Task.Delay(1800);
            await CheckForUpdatesAsync(false);
        }

        private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            await CheckForUpdatesAsync(true);
        }

        private async Task CheckForUpdatesAsync(bool manual)
        {
            if (updateCheckRunning) return;
            updateCheckRunning = true;
            if (CheckUpdatesButton != null)
            {
                CheckUpdatesButton.IsEnabled = false;
                CheckUpdatesButton.Content = T("Checking for updates...");
            }
            if (InstalledVersionText != null) InstalledVersionText.Text = T("Checking for updates...");

            try
            {
                UpdateInfo update = await UpdateService.GetLatestReleaseAsync();
                if (update == null || update.Version.CompareTo(UpdateService.CurrentVersion) <= 0)
                {
                    UpdateVersionLabels();
                    if (manual)
                    {
                        string currentMessage = currentLanguage == "pt-BR"
                            ? "Você já está usando a versão mais recente: " + UpdateService.CurrentVersionText + "."
                            : "You are already using the latest version: " + UpdateService.CurrentVersionText + ".";
                        MessageBox.Show(this, currentMessage, "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    return;
                }

                string versionText = UpdateService.FormatVersion(update.Version);
                if (InstalledVersionText != null)
                    InstalledVersionText.Text = (currentLanguage == "pt-BR" ? "Atualização disponível: " : "Update available: ") + versionText;

                string notes = String.IsNullOrWhiteSpace(update.ReleaseNotes) ? String.Empty : update.ReleaseNotes.Trim();
                if (notes.Length > 900) notes = notes.Substring(0, 900) + "…";
                string question = currentLanguage == "pt-BR"
                    ? "A versão " + versionText + " está disponível.\n\nDeseja baixar e instalar agora? O programa será fechado e aberto novamente. Seus perfis e configurações pessoais serão preservados."
                    : "Version " + versionText + " is available.\n\nDownload and install it now? The application will close and reopen. Your profiles and personal settings will be preserved.";
                if (!String.IsNullOrEmpty(notes)) question += "\n\n" + notes;

                if (MessageBox.Show(this, question, "Raw Accel Reimagined", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                if (CheckUpdatesButton != null) CheckUpdatesButton.Content = T("Downloading update...");
                Progress<int> progress = new Progress<int>(percentage =>
                {
                    if (InstalledVersionText != null)
                        InstalledVersionText.Text = T("Downloading update...") + " " + percentage.ToString(CultureInfo.InvariantCulture) + "%";
                });
                UpdateDownload download = await UpdateService.DownloadAsync(update, progress);
                if (InstalledVersionText != null) InstalledVersionText.Text = T("Preparing installation...");
                StartUpdateInstaller(download.PackagePath, update);
            }
            catch (Exception ex)
            {
                UpdateVersionLabels();
                if (manual)
                {
                    string failure = currentLanguage == "pt-BR"
                        ? "Não foi possível verificar ou baixar a atualização.\n\n" + ex.Message
                        : "The update could not be checked or downloaded.\n\n" + ex.Message;
                    MessageBox.Show(this, failure, "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                updateCheckRunning = false;
                if (CheckUpdatesButton != null)
                {
                    CheckUpdatesButton.IsEnabled = true;
                    CheckUpdatesButton.Content = T("Check for Updates");
                }
            }
        }

        private void StartUpdateInstaller(string packagePath, UpdateInfo update)
        {
            EnsureDriverIdle();
            string installedUpdater = IOPath.Combine(rootDirectory, "RawAccelUpdater.exe");
            if (!File.Exists(installedUpdater))
                throw new FileNotFoundException(currentLanguage == "pt-BR"
                    ? "O componente RawAccelUpdater.exe não foi encontrado."
                    : "RawAccelUpdater.exe was not found.", installedUpdater);

            string temporaryDirectory = IOPath.Combine(IOPath.GetTempPath(), "RawAccelReimagined-Updater-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporaryDirectory);
            string temporaryUpdater = IOPath.Combine(temporaryDirectory, "RawAccelUpdater.exe");
            File.Copy(installedUpdater, temporaryUpdater, true);

            string version = UpdateService.FormatVersion(update.Version);
            SavePendingUpdateAnnouncement(update);
            string normalizedRoot = new DirectoryInfo(rootDirectory).FullName;
            string arguments = "--package " + WindowsCommandLine.QuoteArgument(packagePath) +
                " --target " + WindowsCommandLine.QuoteArgument(normalizedRoot) +
                " --pid " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) +
                " --launch " + WindowsCommandLine.QuoteArgument("RawAccelReimagined.exe") +
                " --version " + WindowsCommandLine.QuoteArgument(version);
            Process.Start(new ProcessStartInfo(temporaryUpdater, arguments)
            {
                WorkingDirectory = temporaryDirectory,
                UseShellExecute = true
            });

            allowApplicationExit = true;
            if (trayIcon != null) trayIcon.Visible = false;
            Close();
        }

        private static string GetUpdateAnnouncementPath()
        {
            return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RawAccelReimagined", "pending-update-announcement.json");
        }

        private static void SavePendingUpdateAnnouncement(UpdateInfo update)
        {
            try
            {
                string path = GetUpdateAnnouncementPath();
                Directory.CreateDirectory(IOPath.GetDirectoryName(path));
                string notes = update.ReleaseNotes ?? String.Empty;
                if (notes.Length > 30000) notes = notes.Substring(0, 30000);
                JObject announcement = new JObject();
                announcement["version"] = UpdateService.FormatVersion(update.Version);
                announcement["releaseName"] = update.ReleaseName ?? String.Empty;
                announcement["releaseNotes"] = notes;
                announcement["releaseUrl"] = update.ReleaseUrl ?? String.Empty;
                announcement["savedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                string temporaryPath = path + ".tmp";
                File.WriteAllText(temporaryPath, announcement.ToString(Formatting.Indented));
                if (File.Exists(path)) File.Delete(path);
                File.Move(temporaryPath, path);
            }
            catch
            {
                // Release notes are optional and must never prevent a verified update.
            }
        }

        private void ShowUpdatedConfirmation()
        {
            string argument = Environment.GetCommandLineArgs().FirstOrDefault(value => value.StartsWith("--updated=", StringComparison.OrdinalIgnoreCase));
            if (String.IsNullOrEmpty(argument)) return;
            string version = argument.Substring("--updated=".Length).Trim('"');
            string releaseNotes = String.Empty;
            string releaseUrl = String.Empty;
            string announcementPath = GetUpdateAnnouncementPath();
            try
            {
                if (File.Exists(announcementPath) && new FileInfo(announcementPath).Length <= 131072)
                {
                    JObject announcement = JObject.Parse(File.ReadAllText(announcementPath));
                    if (String.Equals(announcement.Value<string>("version"), version, StringComparison.OrdinalIgnoreCase))
                    {
                        releaseNotes = announcement.Value<string>("releaseNotes") ?? String.Empty;
                        releaseUrl = announcement.Value<string>("releaseUrl") ?? String.Empty;
                    }
                }
            }
            catch
            {
                releaseNotes = String.Empty;
                releaseUrl = String.Empty;
            }
            finally
            {
                try { if (File.Exists(announcementPath)) File.Delete(announcementPath); }
                catch { }
            }

            string bundledNotes;
            string bundledUrl;
            if (TryLoadBundledReleaseNotes(version, out bundledNotes, out bundledUrl))
            {
                releaseNotes = bundledNotes;
                releaseUrl = bundledUrl;
            }

            ShowWhatsNew(version, releaseNotes, releaseUrl);
        }

        private bool TryLoadBundledReleaseNotes(string version, out string releaseNotes, out string releaseUrl)
        {
            releaseNotes = String.Empty;
            releaseUrl = String.Empty;
            try
            {
                string path = IOPath.Combine(rootDirectory, "release-notes.json");
                if (!File.Exists(path) || new FileInfo(path).Length > 131072) return false;
                JObject document = JObject.Parse(File.ReadAllText(path));
                if (!String.Equals(document.Value<string>("version"), version, StringComparison.OrdinalIgnoreCase)) return false;
                JObject localizedNotes = document["notes"] as JObject;
                if (localizedNotes == null) return false;
                JArray selectedNotes = localizedNotes[Localization.NormalizeLanguage(currentLanguage)] as JArray;
                if (selectedNotes == null || selectedNotes.Count == 0) return false;
                releaseNotes = String.Join("\n", selectedNotes.Values<string>()
                    .Where(note => !String.IsNullOrWhiteSpace(note))
                    .Select(note => "- " + note.Trim()).ToArray());
                releaseUrl = document.Value<string>("releaseUrl") ?? String.Empty;
                return !String.IsNullOrWhiteSpace(releaseNotes);
            }
            catch
            {
                releaseNotes = String.Empty;
                releaseUrl = String.Empty;
                return false;
            }
        }

        private void ShowWhatsNew(string version, string releaseNotes, string releaseUrl)
        {
            whatsNewReleaseUrl = IsTrustedReleaseUrl(releaseUrl) ? releaseUrl : String.Empty;
            WhatsNewTitle.Text = T("What's New");
            WhatsNewSubtitle.Text = currentLanguage == "pt-BR"
                ? "Versão " + version + " instalada com sucesso"
                : "Version " + version + " installed successfully";
            WhatsNewVersion.Text = "v" + version;
            WhatsNewNotes.Text = String.IsNullOrWhiteSpace(releaseNotes)
                ? T("This update was installed successfully. Open the release details to see the complete list of changes.")
                : FormatReleaseNotes(releaseNotes);
            WhatsNewReleaseButton.Visibility = String.IsNullOrEmpty(whatsNewReleaseUrl) ? Visibility.Collapsed : Visibility.Visible;
            WhatsNewOverlay.Visibility = Visibility.Visible;
            Activate();
        }

        private static string FormatReleaseNotes(string releaseNotes)
        {
            string text = releaseNotes.Replace("\r\n", "\n").Replace('\r', '\n');
            text = Regex.Replace(text, @"!\[[^\]]*\]\([^\)]+\)", String.Empty);
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^\)]+\)", "$1");
            text = Regex.Replace(text, @"`([^`]+)`", "$1");
            List<string> lines = new List<string>();
            foreach (string sourceLine in text.Split('\n'))
            {
                string line = sourceLine.TrimEnd();
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("---", StringComparison.Ordinal)) continue;
                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                    line = trimmed.TrimStart('#').Trim();
                else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                    line = "• " + trimmed.Substring(2).Trim();
                else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                    line = trimmed.Substring(2).Trim();
                lines.Add(line);
            }
            return String.Join("\n", lines).Trim();
        }

        private static bool IsTrustedReleaseUrl(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                String.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath.StartsWith("/diskcell/Raw-Accel-Reimagined/", StringComparison.OrdinalIgnoreCase);
        }

        private void CloseWhatsNew_Click(object sender, RoutedEventArgs e)
        {
            WhatsNewOverlay.Visibility = Visibility.Collapsed;
        }

        private void WhatsNewRelease_Click(object sender, RoutedEventArgs e)
        {
            if (!IsTrustedReleaseUrl(whatsNewReleaseUrl)) return;
            Process.Start(new ProcessStartInfo(whatsNewReleaseUrl) { UseShellExecute = true });
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                LoadGuiPreferences();
                ApplyTheme(currentTheme, false);
                LoadSettings(null);
                LoadAdvancedSettings();
                if (AutoUpdateCheckBox != null) AutoUpdateCheckBox.IsChecked = autoCheckUpdates;
                UpdateVersionLabels();
                DriverStatus.Text = T("Ready");
                InputRateText.Text = " " + pollRate.ToString(CultureInfo.InvariantCulture) + " Hz";
                OutputRateText.Text = " " + pollRate.ToString(CultureInfo.InvariantCulture) + " Hz";
                InitializeLanguageSelector();
                InitializeRawInput();
                InitializeGlobalHotkey();
            }
            catch (Exception ex)
            {
                DriverStatus.Text = T("Configuration error");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                MessageBox.Show(T("Unable to load the Raw Accel configuration.") + "\n\n" + ex.Message,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            ShowUpdatedConfirmation();
            CheckForUpdatesOnStartup();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!allowApplicationExit)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnClosing(e);
            if (!e.Cancel && globalHotkey != null) globalHotkey.Unregister();
        }

        protected override void OnClosed(EventArgs e)
        {
            if (globalHotkey != null) globalHotkey.Dispose();
            if (windowSource != null) windowSource.RemoveHook(WindowMessageHook);
            ReleaseRawInputBuffer();
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                if (trayIcon.ContextMenuStrip != null) trayIcon.ContextMenuStrip.Dispose();
                trayIcon.Dispose();
            }
            base.OnClosed(e);
        }

        private void HideToTray()
        {
            if (WindowState != WindowState.Minimized) stateBeforeTray = WindowState;
            ShowInTaskbar = false;
            Hide();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(TrimProcessWorkingSet));
            if (!trayMessageShown && trayIcon != null)
            {
                trayMessageShown = true;
                trayIcon.BalloonTipTitle = T("Raw Accel is still active");
                trayIcon.BalloonTipText = T("Double-click to open or right-click to close.");
                trayIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
                trayIcon.ShowBalloonTip(3500);
            }
        }

        private static void TrimProcessWorkingSet()
        {
            try
            {
                using (Process process = Process.GetCurrentProcess())
                    SetProcessWorkingSetSize(process.Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch
            {
                // Memory trimming is an optional optimization and must never affect tray behavior.
            }
        }

        private void ShowFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = stateBeforeTray == WindowState.Minimized ? WindowState.Normal : stateBeforeTray;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void ExitFromTray()
        {
            try
            {
                EnsureDriverIdle();
                if (trayIcon != null) trayIcon.Text = currentLanguage == "pt-BR" ? "Raw Accel - desativando..." : "Raw Accel - disabling...";
                DriverClient.Deactivate();
                allowApplicationExit = true;
                if (trayIcon != null) trayIcon.Visible = false;
                Close();
            }
            catch (Exception ex)
            {
                if (trayIcon != null) trayIcon.Text = "Raw Accel Reimagined";
                ShowFromTray();
                MessageBox.Show(T("The program was not closed because it could not disable acceleration in the driver.") + "\n\n" + ex.Message,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InitializeRawInput()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            windowSource = HwndSource.FromHwnd(handle);
            if (windowSource == null) throw new InvalidOperationException(T("Unable to connect the window to Raw Input."));
            windowSource.AddHook(WindowMessageHook);
            globalHotkey = new GlobalHotkeyService(handle);
            RAWINPUTDEVICE[] devices = new RAWINPUTDEVICE[1];
            devices[0].usUsagePage = 0x01;
            devices[0].usUsage = 0x02;
            devices[0].dwFlags = RIDEV_INPUTSINK;
            devices[0].hwndTarget = handle;
            if (!RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                throw new InvalidOperationException(T("Windows rejected Raw Input registration."));
        }

        private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WM_INPUT) ProcessRawMouseInput(lParam);
            if (message == GlobalHotkeyService.HotkeyMessage && globalHotkey != null && globalHotkey.MatchesMessage(wParam, lParam))
            {
                handled = true;
                Dispatcher.BeginInvoke(new Action(async () =>
                {
                    if (quickProfileSwitchInProgress || allowApplicationExit || !globalHotkey.CanSwitchProfiles) return;
                    string active = ReadTrayActiveProfile(true);
                    string next = GlobalHotkeyService.NextProfile(TrayProfileNames(), active);
                    if (next != null && !String.Equals(next, active, StringComparison.OrdinalIgnoreCase))
                        await SwitchTrayProfileAsync(next);
                }));
            }
            return IntPtr.Zero;
        }

        private void ProcessRawMouseInput(IntPtr rawInputHandle)
        {
            uint size = 0;
            uint headerSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
            if (GetRawInputData(rawInputHandle, RID_INPUT, IntPtr.Zero, ref size, headerSize) == UInt32.MaxValue || size < headerSize + 24) return;
            EnsureRawInputBuffer((int)size);
            IntPtr pointer = rawInputBufferHandle.AddrOfPinnedObject();
            if (GetRawInputData(rawInputHandle, RID_INPUT, pointer, ref size, headerSize) == UInt32.MaxValue) return;
            RAWINPUTHEADER header = (RAWINPUTHEADER)Marshal.PtrToStructure(pointer, typeof(RAWINPUTHEADER));
            if (header.dwType != RIM_TYPEMOUSE) return;
            int offset = (int)headerSize;
            int dx = BitConverter.ToInt32(rawInputBuffer, offset + 12);
            int dy = BitConverter.ToInt32(rawInputBuffer, offset + 16);
            uint extra = BitConverter.ToUInt32(rawInputBuffer, offset + 20);
            if (dx == 0 && dy == 0) return;
            IntPtr device = Marshal.ReadIntPtr(pointer, 2 * sizeof(uint));
            HandleMousePacket(dx, dy, extra, device);
        }

        private void EnsureRawInputBuffer(int requiredSize)
        {
            if (rawInputBuffer != null && rawInputBuffer.Length >= requiredSize) return;
            ReleaseRawInputBuffer();
            rawInputBuffer = new byte[Math.Max(InitialRawInputBufferSize, requiredSize)];
            rawInputBufferHandle = GCHandle.Alloc(rawInputBuffer, GCHandleType.Pinned);
        }

        private void ReleaseRawInputBuffer()
        {
            if (rawInputBufferHandle.IsAllocated) rawInputBufferHandle.Free();
            rawInputBuffer = null;
        }

        private void HandleMousePacket(int dx, int dy, uint extraInformation, IntPtr device)
        {
            long now = Stopwatch.GetTimestamp();
            if (lastRawTimestamp == 0)
            {
                lastRawTimestamp = now;
                lastPollingDevice = device;
                return;
            }
            double elapsedMs = (now - lastRawTimestamp) * 1000.0 / Stopwatch.Frequency;
            lastRawTimestamp = now;
            CapturePollingSample(device, elapsedMs);
            if (elapsedMs <= 0 || elapsedMs > 100) elapsedMs = 1000.0 / Math.Max(125, pollRate);

            double packetOutputSpeed = Math.Sqrt((double)dx * dx + (double)dy * dy) / elapsedMs;
            if (!hasSmoothedSpeed)
            {
                smoothedOutputSpeed = packetOutputSpeed;
                hasSmoothedSpeed = true;
            }
            else smoothedOutputSpeed = smoothedOutputSpeed * 0.72 + packetOutputSpeed * 0.28;

            double directInputSpeed = 0;
            double directRatio = 0;
            bool hasOriginalPacket = TryReadOriginalPacket(extraInformation, elapsedMs, packetOutputSpeed, out directInputSpeed, out directRatio);
            if (hasOriginalPacket)
            {
                smoothedInputSpeed = smoothedInputSpeed <= 0 ? directInputSpeed : smoothedInputSpeed * 0.72 + directInputSpeed * 0.28;
            }

            lastMouseDx = dx;
            lastMouseDy = dy;
            UpdateLastMoveText();
            if ((now - lastMarkerTimestamp) * 1000.0 / Stopwatch.Frequency < 14) return;
            lastMarkerTimestamp = now;

            if (hasOriginalPacket)
            {
                lastMarkerInputSpeed = smoothedInputSpeed;
                lastMarkerRatio = CurveRatioAt(lastMarkerInputSpeed);
            }
            else
            {
                FindCurvePositionFromOutput(smoothedOutputSpeed, out lastMarkerInputSpeed, out lastMarkerRatio);
            }
            hasMouseMarker = true;
            PositionMouseMarker();
        }

        private void CapturePollingSample(IntPtr device, double elapsedMs)
        {
            // The estimate uses consecutive movement packets from one device, before the graph's timing fallback.
            if (device != lastPollingDevice || elapsedMs <= 0 || elapsedMs > 20)
            {
                lastPollingDevice = device;
                pollingIntervalCount = 0;
                pollingIntervalTotal = 0;
                return;
            }
            pollingIntervalTotal += elapsedMs;
            pollingIntervalCount++;
            if (pollingIntervalCount < 32) return;
            measuredPollingRate = (int)Math.Round(1000 * pollingIntervalCount / pollingIntervalTotal);
            pollingIntervalCount = 0;
            pollingIntervalTotal = 0;
        }

        private void UpdateLastMoveText()
        {
            string label = currentLanguage == "pt-BR" ? "Último" : "Last";
            LastMoveText.Text = label + " (x, y): (" + lastMouseDx.ToString(CultureInfo.InvariantCulture) + ", " + lastMouseDy.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private bool TryReadOriginalPacket(uint extra, double elapsedMs, double outputSpeed, out double inputSpeed, out double ratio)
        {
            inputSpeed = 0;
            ratio = 0;
            if (extra == 0 || displayedCurve.Count < 2) return false;
            short originalX = unchecked((short)(extra & 0xFFFF));
            short originalY = unchecked((short)((extra >> 16) & 0xFFFF));
            double magnitude = Math.Sqrt((double)originalX * originalX + (double)originalY * originalY);
            if (magnitude < 0.5) return false;
            inputSpeed = magnitude / elapsedMs;
            if (inputSpeed <= 0 || inputSpeed > Math.Max(160, chartXMax * 2.0)) return false;
            ratio = outputSpeed / inputSpeed;
            double expected = CurveRatioAt(inputSpeed);
            return ratio > 0 && Math.Abs(ratio - expected) <= Math.Max(0.75, expected * 0.55);
        }

        private void FindCurvePositionFromOutput(double outputSpeed, out double inputSpeed, out double ratio)
        {
            CurveMath.FindCurvePositionFromOutput(displayedCurve, chartXMax, outputSpeed, out inputSpeed, out ratio);
        }

        private double CurveRatioAt(double inputSpeed)
        {
            return CurveMath.CurveRatioAt(displayedCurve, chartXMax, inputSpeed);
        }

        private void LoadGuiPreferences()
        {
            string path = IOPath.Combine(rootDirectory, ".config");
            JObject gui = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject();
            if (gui["DPI"] != null) displayDpi = gui["DPI"].Value<int>();
            if (gui["PollRate"] != null) pollRate = gui["PollRate"].Value<int>();

            string reimaginedPath = IOPath.Combine(rootDirectory, ".reimagined.config");
            bool hasReimaginedPreferences = File.Exists(reimaginedPath);
            JObject reimagined = hasReimaginedPreferences
                ? JObject.Parse(File.ReadAllText(reimaginedPath))
                : new JObject();
            JToken language = reimagined["Language"] ?? gui["Language"];
            if (Localization.NormalizeLanguage(language == null ? null : language.ToString()) == Localization.PortugueseLanguage)
                currentLanguage = Localization.PortugueseLanguage;
            JToken theme = reimagined["Theme"] ?? gui["Theme"];
            if (theme != null && ThemeManager.IsKnownTheme(theme.ToString())) currentTheme = theme.ToString();
            JToken autoUpdates = reimagined["AutoCheckUpdates"] ?? gui["AutoCheckUpdates"];
            if (autoUpdates != null && autoUpdates.Type == JTokenType.Boolean) autoCheckUpdates = autoUpdates.Value<bool>();
            JToken hotkey = reimagined["GlobalProfileHotkey"];
            int digit;
            bool validHotkey = GlobalHotkeyService.TryParse(hotkey != null && hotkey.Type == JTokenType.String ? (string)hotkey : null, out digit);
            if (validHotkey)
                globalHotkeyDigit = digit;
            JToken enabled = reimagined["GlobalProfileHotkeyEnabled"];
            globalHotkeyEnabled = validHotkey && enabled != null && enabled.Type == JTokenType.Boolean && enabled.Value<bool>();
            double savedChartRange;
            if (TryReadJsonDouble(reimagined["LutChartViewRange"], out savedChartRange) && savedChartRange >= 0 && savedChartRange <= 1000)
                manualLutChartInputMaximum = savedChartRange;
            ignoredDeviceIds.Clear();
            JArray ignored = (reimagined["IgnoredDeviceIds"] ?? gui["IgnoredDeviceIds"]) as JArray;
            if (ignored != null)
                foreach (JToken id in ignored)
                    if (!String.IsNullOrWhiteSpace(id.ToString())) ignoredDeviceIds.Add(id.ToString());
            if (!hasReimaginedPreferences && (language != null || ignored != null || theme != null)) SaveReimaginedPreferences();
        }

        private void InitializeGlobalHotkey()
        {
            HotkeyCombinationBox.Items.Clear();
            for (int digit = 1; digit <= 9; digit++) HotkeyCombinationBox.Items.Add(GlobalHotkeyService.Format(digit));
            HotkeyCombinationBox.SelectedIndex = globalHotkeyDigit - 1;
            EnableGlobalHotkeyCheck.IsChecked = globalHotkeyEnabled;
            if (!globalHotkeyEnabled) HotkeyStatus.Text = T("Global shortcut disabled");
            else HotkeyStatus.Text = globalHotkey.TryRegister(globalHotkeyDigit)
                ? T("Global shortcut registered") : T("Windows could not register this shortcut. It may already be in use.");
        }

        private void SaveGlobalHotkey_Click(object sender, RoutedEventArgs e)
        {
            int digit;
            bool enabled = EnableGlobalHotkeyCheck.IsChecked == true;
            if (globalHotkey == null || !GlobalHotkeyService.TryParse(HotkeyCombinationBox.SelectedItem as string, out digit) ||
                (enabled && !globalHotkey.TryRegister(digit)))
            {
                HotkeyStatus.Text = T("Windows could not register this shortcut. It may already be in use.");
                return;
            }

            bool previousEnabled = globalHotkeyEnabled;
            int previousDigit = globalHotkeyDigit;
            if (!enabled) globalHotkey.Unregister();
            globalHotkeyEnabled = enabled;
            globalHotkeyDigit = digit;
            try
            {
                SaveReimaginedPreferences();
                HotkeyStatus.Text = T(enabled ? "Global shortcut registered" : "Global shortcut disabled");
            }
            catch (Exception)
            {
                globalHotkeyEnabled = previousEnabled;
                globalHotkeyDigit = previousDigit;
                globalHotkey.Unregister();
                if (previousEnabled) globalHotkey.TryRegister(previousDigit);
                HotkeyStatus.Text = T("Could not save the global shortcut.");
            }
        }

        private void EnsureDriverIdle()
        {
            if (quickProfileSwitchInProgress) throw new InvalidOperationException(WriterBusyMessage);
            driverClient.EnsureWriterIdle(WriterBusyMessage);
        }

        private void LoadSettings(string profileToSelect)
        {
            loading = true;
            try
            {
                settings = ReadSettingsWithRecovery();
                LoadProfile(PopulateProfileSelector(profileToSelect));
            }
            finally
            {
                loading = false;
            }
        }

        private int PopulateProfileSelector(string profileToSelect)
        {
            JArray profiles = settings["profiles"] as JArray;
            if (profiles == null || profiles.Count == 0) throw new InvalidDataException(T("No profiles were found in settings.json."));
            ProfileBox.Items.Clear();
            int selected = 0;
            for (int i = 0; i < profiles.Count; i++)
            {
                string name = profiles[i]["name"] == null ? "Profile " + (i + 1) : profiles[i]["name"].ToString();
                ProfileBox.Items.Add(name);
                if (name == profileToSelect) selected = i;
            }
            ProfileBox.SelectedIndex = selected;
            return selected;
        }

        private JObject ReadSettingsWithRecovery()
        {
            return SettingsStore.ReadSettingsWithRecovery(
                settingsPath,
                IOPath.Combine(rootDirectory, "backups", "modern-ui"),
                delegate(string backupPath, Exception loadError)
                {
                    CrashReporter.Log("settings.json could not be read; restored from backup: " + backupPath, loadError);
                });
        }

        private void LoadProfile(int index)
        {
            JArray profiles = settings["profiles"] as JArray;
            if (profiles == null || index < 0 || index >= profiles.Count) return;
            JObject profile = (JObject)profiles[index];
            JObject accel = (JObject)profile["Whole or horizontal accel parameters"];
            JObject domain = (JObject)profile["Stretches domain for horizontal vs vertical inputs"];
            JObject range = (JObject)profile["Stretches accel range for horizontal vs vertical inputs"];

            double sens = GetDouble(profile, "Output DPI", 1000) / 1000.0;
            double ratio = GetDouble(profile, "Y/X output DPI ratio (vertical sens multiplier)", 1);
            double rotation = GetDouble(profile, "Degrees of rotation", 0);
            double decay = GetDouble(accel, "decayRate", 1);
            double offset = GetDouble(accel, "inputOffset", 0);
            double limit = GetDouble(accel, "limit", 0);
            double classicAcceleration = GetDouble(accel, "acceleration", 0.005);
            double classicExponent = GetDouble(accel, "exponentClassic", 2);
            JObject cap = accel == null ? null : accel["Cap / Jump"] as JObject;
            double classicCapInput = GetDouble(cap, "x", 15);
            double classicCapOutput = GetDouble(cap, "y", 1.5);
            double anisotropy = domain == null ? 1 : GetDouble(domain, "y", 1);
            double verticalRange = range == null ? 1 : GetDouble(range, "y", 1);

            SensBox.Text = FormatNumber(sens);
            RatioBox.Text = FormatNumber(ratio);
            RotationBox.Text = FormatNumber(rotation);
            DecayBox.Text = FormatNumber(decay);
            OffsetBox.Text = FormatNumber(offset);
            LimitBox.Text = FormatNumber(limit);
            ClassicAccelerationBox.Text = FormatFlexibleNumber(classicAcceleration);
            ClassicExponentBox.Text = FormatNumber(classicExponent);
            ClassicOffsetBox.Text = FormatNumber(offset);
            ClassicCapInputBox.Text = FormatNumber(classicCapInput);
            ClassicCapOutputBox.Text = FormatNumber(classicCapOutput);
            AnisotropyBox.Text = FormatNumber(anisotropy);
            VerticalRangeBox.Text = FormatNumber(verticalRange);
            SensCurrent.Text = FormatNumber(sens);
            RatioCurrent.Text = FormatNumber(ratio);
            RotationCurrent.Text = FormatNumber(rotation);
            DecayCurrent.Text = FormatNumber(decay);
            OffsetCurrent.Text = FormatNumber(offset);
            LimitCurrent.Text = FormatNumber(limit);
            ClassicAccelerationCurrent.Text = FormatFlexibleNumber(classicAcceleration);
            ClassicExponentCurrent.Text = FormatNumber(classicExponent);
            ClassicOffsetCurrent.Text = FormatNumber(offset);
            ClassicCapInputCurrent.Text = FormatNumber(classicCapInput);
            ClassicCapOutputCurrent.Text = FormatNumber(classicCapOutput);
            GainToggle.IsChecked = accel != null && accel["Gain / Velocity"] != null && accel["Gain / Velocity"].Value<bool>();
            ClassicGainToggle.IsChecked = GainToggle.IsChecked;
            SelectClassicCapMode(accel == null || accel["Cap mode"] == null ? "output" : accel["Cap mode"].ToString());

            string mode = accel == null || accel["mode"] == null ? "natural" : accel["mode"].ToString();
            LoadAdditionalCurveValues(accel, mode);
            LoadLutWorkingPoints(accel, mode, profile["name"] == null ? null : profile["name"].ToString());
            SelectMode(mode);
            UpdateCurveEditor();
            StatRatio.Text = ratio.ToString("0.00", CultureInfo.InvariantCulture);
            StatDpi.Text = displayDpi.ToString(CultureInfo.InvariantCulture);
            UpdateManagedProfileSource();
            UpdateProfileAssignmentNotice();
            DrawChart();
        }

        private void UpdateManagedProfileSource()
        {
            if (ManagedProfileSourceText == null) return;
            string selected = ProfileBox == null || ProfileBox.SelectedItem == null ? "—" : ProfileBox.SelectedItem.ToString();
            ManagedProfileSourceText.Text = T("Selected profile") + ": " + selected;
            if (ReplacementProfileBox == null || settings == null) return;
            string previousReplacement = ReplacementProfileBox.SelectedItem == null ? null : ReplacementProfileBox.SelectedItem.ToString();
            ReplacementProfileBox.Items.Clear();
            JArray profiles = settings["profiles"] as JArray;
            if (profiles != null)
            {
                foreach (JObject profile in profiles.OfType<JObject>())
                {
                    string name = profile["name"] == null ? null : profile["name"].ToString();
                    if (!String.IsNullOrWhiteSpace(name) && !String.Equals(name, selected, StringComparison.Ordinal))
                        ReplacementProfileBox.Items.Add(name);
                }
            }
            int previousIndex = String.IsNullOrEmpty(previousReplacement) ? -1 : ReplacementProfileBox.Items.IndexOf(previousReplacement);
            ReplacementProfileBox.SelectedIndex = previousIndex >= 0 ? previousIndex : (ReplacementProfileBox.Items.Count > 0 ? 0 : -1);
            if (DeleteProfileButton != null) DeleteProfileButton.IsEnabled = ReplacementProfileBox.Items.Count > 0;
        }

        private void UpdateProfileAssignmentNotice()
        {
            if (ProfileAssignmentNotice == null || ProfileAssignmentStatus == null || settings == null ||
                ProfileBox == null || ProfileBox.SelectedItem == null) return;

            string selectedProfile = ProfileBox.SelectedItem.ToString();
            List<Tuple<string, string>> associations = ProfileService.GetNamedDeviceAssociations(settings);

            List<string> controlledDevices = associations
                .Where(item => String.Equals(item.Item2, selectedProfile, StringComparison.OrdinalIgnoreCase))
                .Select(item => item.Item1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (controlledDevices.Count > 0)
            {
                ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                    ? "Este perfil controla: " + String.Join(", ", controlledDevices) + "."
                    : "This profile controls: " + String.Join(", ", controlledDevices) + ".";
                ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(Color.FromRgb(32, 197, 107));
                ProfileAssignmentStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
                return;
            }

            List<Tuple<string, string>> otherAssociations = associations
                .Where(item => !String.Equals(item.Item2, selectedProfile, StringComparison.OrdinalIgnoreCase)).ToList();
            if (otherAssociations.Count == 1)
            {
                Tuple<string, string> association = otherAssociations[0];
                ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                    ? "O mouse \"" + association.Item1 + "\" usa o perfil \"" + association.Item2 + "\". Alterações em \"" + selectedProfile + "\" não terão efeito nele."
                    : "Mouse \"" + association.Item1 + "\" uses profile \"" + association.Item2 + "\". Changes to \"" + selectedProfile + "\" will not affect it.";
                ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                ProfileAssignmentStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                return;
            }
            if (otherAssociations.Count > 1)
            {
                ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                    ? otherAssociations.Count.ToString(CultureInfo.InvariantCulture) + " mouses usam outros perfis. Alterações em \"" + selectedProfile + "\" não terão efeito neles."
                    : otherAssociations.Count.ToString(CultureInfo.InvariantCulture) + " mice use other profiles. Changes to \"" + selectedProfile + "\" will not affect them.";
                ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                ProfileAssignmentStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                return;
            }

            bool isDefaultProfile = ProfileBox.SelectedIndex == 0;
            ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                ? (isDefaultProfile
                    ? "Este é o perfil padrão usado por mouses sem uma associação específica."
                    : "Nenhum mouse está associado a este perfil; suas alterações não afetarão um mouse atribuído a outro perfil.")
                : (isDefaultProfile
                    ? "This is the default profile used by mice without a specific association."
                    : "No mouse is associated with this profile; its changes will not affect a mouse assigned to another profile.");
            ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(ThemeColor("Accent"));
            ProfileAssignmentStatus.Foreground = new SolidColorBrush(ThemeColor("AccentHover"));
        }

        private static double GetDouble(JObject obj, string key, double fallback)
        {
            if (obj == null || obj[key] == null) return fallback;
            try
            {
                return obj[key].Value<double>();
            }
            catch
            {
                double result;
                string text = obj[key].ToString().Trim().Replace(',', '.');
                return Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? result : fallback;
            }
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static string FormatFlexibleNumber(double value)
        {
            return value.ToString("0.#####", CultureInfo.InvariantCulture);
        }

        private void SelectClassicCapMode(string mode)
        {
            SelectCapMode(ClassicCapModeBox, mode);
        }

        private static void SelectCapMode(ComboBox box, string mode)
        {
            if (box == null) return;
            for (int index = 0; index < box.Items.Count; index++)
            {
                ComboBoxItem item = box.Items[index] as ComboBoxItem;
                if (item != null && String.Equals(Convert.ToString(item.Tag), mode, StringComparison.OrdinalIgnoreCase))
                {
                    box.SelectedIndex = index;
                    return;
                }
            }
            box.SelectedIndex = 2;
        }

        private static string SelectedCapMode(ComboBox box)
        {
            ComboBoxItem item = box == null ? null : box.SelectedItem as ComboBoxItem;
            string value = item == null ? null : Convert.ToString(item.Tag);
            return String.IsNullOrEmpty(value) ? "output" : value;
        }

        private void SelectMode(string mode)
        {
            for (int i = 0; i < ModeBox.Items.Count; i++)
            {
                ComboBoxItem item = ModeBox.Items[i] as ComboBoxItem;
                if (item != null && String.Equals(Convert.ToString(item.Tag), mode, StringComparison.OrdinalIgnoreCase))
                {
                    ModeBox.SelectedIndex = i;
                    return;
                }
            }
            ModeBox.SelectedIndex = 0;
        }

        private string SelectedMode()
        {
            ComboBoxItem item = ModeBox.SelectedItem as ComboBoxItem;
            if (item == null) return "natural";
            string value = Convert.ToString(item.Tag);
            return String.IsNullOrEmpty(value) ? "natural" : value;
        }

        private void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) && lutWorkingPoints.Count < 2)
                InitializeIdentityLutPoints();
            UpdateCurveEditor();
            if (!loading && settings != null && IsLoaded)
            {
                if (additionalCurveEditors.ContainsKey(SelectedMode())) MarkCurvePendingAndRedraw();
                else DrawChart();
            }
        }

        private void UpdateCurveEditor()
        {
            if (CurveParametersCard == null || ClassicParametersCard == null || CurveModeNotice == null
                || LutEditorCard == null || AdditionalCurveCard == null || ModeBox == null) return;
            string mode = SelectedMode();
            CurveParametersCard.Visibility = mode == "natural" ? Visibility.Visible : Visibility.Collapsed;
            ClassicParametersCard.Visibility = mode == "classic" ? Visibility.Visible : Visibility.Collapsed;
            LutEditorCard.Visibility = mode == "lut" ? Visibility.Visible : Visibility.Collapsed;
            CurveModeNotice.Visibility = mode == "noaccel" ? Visibility.Visible : Visibility.Collapsed;
            bool additionalEditor = ShowAdditionalCurveEditor(mode);
            if (mode == "lut") UpdateLutPointsDisplay();
            if (CurveDragHint == null) return;
            string hint = "Convert this curve to LUT for free editing";
            switch (mode)
            {
                case "natural": hint = "Drag Natural handles, then press Save & Apply"; break;
                case "classic": hint = "Drag Classic handles, then press Save & Apply"; break;
                case "lut": hint = "Drag LUT points freely, then press Save & Apply"; break;
                default:
                    if (additionalEditor) hint = "Edit the curve parameters, then press Save & Apply";
                    break;
            }
            CurveDragHint.Text = T(hint);
        }

        private void LoadLutWorkingPoints(JObject accel, string mode, string profileName)
        {
            lutWorkingPoints.Clear();
            lutUndoHistory.Clear();
            lutRedoHistory.Clear();
            selectedLutPointIndex = -1;
            activeLutPointIndex = -1;
            if (accel != null && String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase))
            {
                JArray data = accel["data"] as JArray;
                if (data != null)
                {
                    for (int i = 0; i + 1 < data.Count; i += 2)
                    {
                        double x;
                        double y;
                        if (TryReadJsonDouble(data[i], out x) && TryReadJsonDouble(data[i + 1], out y) && x >= 0 && y >= 0)
                            lutWorkingPoints.Add(new Point(x, y));
                    }
                }
            }
            if (String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase) && lutWorkingPoints.Count < 2)
                InitializeIdentityLutPoints();
            NormalizeLutPoints();
            UpdateLutPointsDisplay();
            UpdateLutHistoryButtons();
        }

        private static bool TryReadJsonDouble(JToken token, out double value)
        {
            value = 0;
            if (token == null) return false;
            try
            {
                JValue scalar = token as JValue;
                object rawValue = scalar == null ? null : scalar.Value;
                if (rawValue == null) return false;
                value = Convert.ToDouble(rawValue, CultureInfo.InvariantCulture);
                return !Double.IsNaN(value) && !Double.IsInfinity(value);
            }
            catch (FormatException) { return false; }
            catch (InvalidCastException) { return false; }
            catch (OverflowException) { return false; }
        }

        private void InitializeIdentityLutPoints()
        {
            lutWorkingPoints.Clear();
            foreach (CurvePoint point in CurveMath.CreateIdentityLutPoints(5.0, 8))
                lutWorkingPoints.Add(new Point(point.X, point.Y));
            selectedLutPointIndex = -1;
            UpdateLutPointsDisplay();
        }

        private void NormalizeLutPoints()
        {
            List<CurvePoint> normalized = CurveMath.NormalizeLutPoints(
                lutWorkingPoints.Select(point => new CurvePoint(point.X, point.Y)).ToList(),
                MaximumLutPoints,
                MinimumLutPointGap);
            lutWorkingPoints.Clear();
            foreach (CurvePoint point in normalized) lutWorkingPoints.Add(new Point(point.X, point.Y));
        }

        private void UpdateLutPointsDisplay()
        {
            if (LutPointsBox == null || LutPointsSummary == null) return;
            LutPointsBox.Text = String.Join("; ", lutWorkingPoints.Select(point =>
                point.X.ToString("0.######", CultureInfo.InvariantCulture) + "," + point.Y.ToString("0.######", CultureInfo.InvariantCulture)).ToArray());
            LutPointsBox.ToolTip = T("Paste points as x,y;x,y. Input speeds above 40 counts/ms are supported.");
            LutPointsSummary.Text = lutWorkingPoints.Count.ToString(CultureInfo.InvariantCulture) + " " + T("editable points");
            LutPointsSummary.Foreground = new SolidColorBrush(Color.FromRgb(143, 160, 184));
            if (RemoveLutPointButton != null)
                RemoveLutPointButton.IsEnabled = selectedLutPointIndex > 0 && selectedLutPointIndex < lutWorkingPoints.Count - 1 && lutWorkingPoints.Count > 2;
        }

        private double GetChartInputMaximum()
        {
            if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase)) return DefaultChartInputMaximum;
            if (manualLutChartInputMaximum > 0) return manualLutChartInputMaximum;
            double largestPoint = lutWorkingPoints.Count == 0 ? 0 : lutWorkingPoints.Max(point => point.X);
            double desired = Math.Max(MinimumLutChartInputMaximum, largestPoint * 1.15);
            return RoundUpChartInputMaximum(desired);
        }

        private static double RoundUpChartInputMaximum(double value)
        {
            return CurveMath.RoundUpChartInputMaximum(value, MinimumLutChartInputMaximum);
        }

        private void SetLutChartViewRange(double value, bool savePreference)
        {
            manualLutChartInputMaximum = value <= 0 ? 0 : Math.Max(10, Math.Min(1000, value));
            if (LutChartViewRangeBox != null)
                LutChartViewRangeBox.Text = FormatNumber(manualLutChartInputMaximum);
            if (savePreference) SaveReimaginedPreferences();
            if (IsLoaded && settings != null) DrawChart();
        }

        private void LutChartViewRangeBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ApplyLutChartViewRange();
        }

        private void LutChartViewRangeBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            ApplyLutChartViewRange();
            e.Handled = true;
        }

        private void ApplyLutChartViewRange()
        {
            double value = ParseOrDefault(LutChartViewRangeBox == null ? null : LutChartViewRangeBox.Text, -1);
            if (value < 0 || value > 1000)
            {
                if (LutChartViewRangeBox != null) LutChartViewRangeBox.Text = FormatNumber(manualLutChartInputMaximum);
                return;
            }
            SetLutChartViewRange(value, true);
        }

        private void ChartZoomIn_Click(object sender, RoutedEventArgs e)
        {
            double current = chartXMax;
            for (int i = LutChartZoomSteps.Length - 1; i >= 0; i--)
            {
                if (LutChartZoomSteps[i] < current - 0.01)
                {
                    SetLutChartViewRange(LutChartZoomSteps[i], true);
                    return;
                }
            }
        }

        private void ChartZoomOut_Click(object sender, RoutedEventArgs e)
        {
            double current = chartXMax;
            for (int i = 0; i < LutChartZoomSteps.Length; i++)
            {
                if (LutChartZoomSteps[i] > current + 0.01)
                {
                    SetLutChartViewRange(LutChartZoomSteps[i], true);
                    return;
                }
            }
        }

        private List<Point> CopyLutPoints()
        {
            return lutWorkingPoints.Select(point => new Point(point.X, point.Y)).ToList();
        }

        private void PushLutUndoState()
        {
            lutUndoHistory.Push(CopyLutPoints());
            lutRedoHistory.Clear();
            UpdateLutHistoryButtons();
        }

        private void RestoreLutHistoryState(Stack<List<Point>> source, Stack<List<Point>> destination)
        {
            if (source.Count == 0) return;
            destination.Push(CopyLutPoints());
            List<Point> restored = source.Pop();
            lutWorkingPoints.Clear();
            lutWorkingPoints.AddRange(restored);
            selectedLutPointIndex = -1;
            activeLutPointIndex = -1;
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
            UpdateLutHistoryButtons();
        }

        private void LutUndo_Click(object sender, RoutedEventArgs e)
        {
            RestoreLutHistoryState(lutUndoHistory, lutRedoHistory);
        }

        private void LutRedo_Click(object sender, RoutedEventArgs e)
        {
            RestoreLutHistoryState(lutRedoHistory, lutUndoHistory);
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) ||
                (LutPointsBox != null && LutPointsBox.IsKeyboardFocusWithin) ||
                (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control) return;

            if (e.Key == Key.Z)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                    RestoreLutHistoryState(lutRedoHistory, lutUndoHistory);
                else
                    RestoreLutHistoryState(lutUndoHistory, lutRedoHistory);
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                RestoreLutHistoryState(lutRedoHistory, lutUndoHistory);
                e.Handled = true;
            }
        }

        private void UpdateLutHistoryButtons()
        {
            if (LutUndoButton != null) LutUndoButton.IsEnabled = lutUndoHistory.Count > 0;
            if (LutRedoButton != null) LutRedoButton.IsEnabled = lutRedoHistory.Count > 0;
        }

        private bool TryReadLutPointsFromEditor(out List<Point> points, out string error)
        {
            points = new List<Point>();
            error = null;
            string text = LutPointsBox == null ? String.Empty : LutPointsBox.Text;
            List<CurvePoint> parsed;
            if (!CurveMath.TryParseLutPoints(text, MaximumLutPoints, MinimumLutPointGap, out parsed))
            {
                error = T("Invalid LUT points. Use x,y;x,y with at least two points in ascending input-speed order.");
                return false;
            }
            foreach (CurvePoint point in parsed) points.Add(new Point(point.X, point.Y));
            return true;
        }

        private bool TryUseTypedLutPoints(bool recordHistory)
        {
            List<Point> points;
            string error;
            if (!TryReadLutPointsFromEditor(out points, out error))
            {
                if (LutPointsSummary != null)
                {
                    LutPointsSummary.Text = error;
                    LutPointsSummary.Foreground = new SolidColorBrush(Color.FromRgb(255, 98, 128));
                }
                return false;
            }

            if (recordHistory) PushLutUndoState();
            lutWorkingPoints.Clear();
            lutWorkingPoints.AddRange(points);
            selectedLutPointIndex = -1;
            activeLutPointIndex = -1;
            UpdateLutPointsDisplay();
            if (LutPointsSummary != null)
            {
                LutPointsSummary.Text = T("Typed LUT points loaded — press Save & Apply");
                LutPointsSummary.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            }
            MarkCurvePendingAndRedraw();
            return true;
        }

        private void UseTypedLutPoints_Click(object sender, RoutedEventArgs e)
        {
            TryUseTypedLutPoints(true);
        }

        private double ReadNumber(TextBox box, string label)
        {
            double value;
            string text = box.Text.Trim().Replace(',', '.');
            if (!Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || Double.IsNaN(value) || Double.IsInfinity(value))
                throw new InvalidDataException(String.Format(T("Invalid value in {0}."), T(label)));
            return value;
        }

        private void NumericBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box != null) box.SelectAll();
        }

        private void NumericBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box != null && !box.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                box.Focus();
            }
        }

        private void NumericBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null) return;
            if (e.Text == "." || e.Text == ",")
            {
                InsertDecimalSeparator(box);
                e.Handled = true;
                return;
            }
            foreach (char character in e.Text)
            {
                if (!Char.IsDigit(character) && character != '-')
                {
                    e.Handled = true;
                    return;
                }
            }
            if (e.Text == "-" && (box.SelectionStart != 0 || box.Text.Contains("-"))) e.Handled = true;
        }

        private void NumericBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box != null && e.Key == Key.Decimal)
            {
                InsertDecimalSeparator(box);
                e.Handled = true;
            }
        }

        private static void InsertDecimalSeparator(TextBox box)
        {
            int start = box.SelectionStart;
            string text = box.Text ?? String.Empty;
            if (box.SelectionLength > 0) text = text.Remove(start, box.SelectionLength);
            text = text.Replace(',', '.');
            int existing = text.IndexOf('.');
            if (existing >= 0)
            {
                box.Text = text;
                box.CaretIndex = existing + 1;
                return;
            }
            if (text.Length == 0 || text == "-")
            {
                text += "0";
                start = text.Length;
            }
            box.Text = text.Insert(start, ".");
            box.CaretIndex = start + 1;
        }

        private void NumericBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null) return;
            double value;
            if (Double.TryParse((box.Text ?? String.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                box.Text = (box == DeviceDpiBox || box == DevicePollRateBox)
                    ? value.ToString("0", CultureInfo.InvariantCulture)
                    : (box.Tag is CurveParameter ? value.ToString("R", CultureInfo.InvariantCulture)
                        : box == ClassicAccelerationBox ? FormatFlexibleNumber(value) : FormatNumber(value));
            if (box.Tag is CurveParameter && !loading && IsLoaded && settings != null)
            {
                MarkCurvePendingAndRedraw();
                return;
            }
            if (IsLoaded && settings != null) DrawChart();
        }

        private void CurveParameter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!loading && IsLoaded && settings != null) DrawChart();
        }

        private void Charts_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Visible;
            AdvancedPage.Visibility = Visibility.Collapsed;
            ThemesPage.Visibility = Visibility.Collapsed;
            HelpPage.Visibility = Visibility.Collapsed;
            UpdateNavigationAppearance();
        }

        private void Advanced_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Collapsed;
            AdvancedPage.Visibility = Visibility.Visible;
            ThemesPage.Visibility = Visibility.Collapsed;
            HelpPage.Visibility = Visibility.Collapsed;
            UpdateNavigationAppearance();
            LoadAdvancedSettings();
            RefreshConnectedDevices();
        }

        private void UpdateNavigationAppearance()
        {
            if (ChartsNavText == null || AdvancedNavText == null || ThemesNavText == null || HelpNavText == null) return;
            bool charts = ChartsPage.Visibility == Visibility.Visible;
            bool advanced = AdvancedPage.Visibility == Visibility.Visible;
            bool themes = ThemesPage.Visibility == Visibility.Visible;
            bool help = HelpPage.Visibility == Visibility.Visible;
            SolidColorBrush accent = new SolidColorBrush(ThemeColor("Accent"));
            SolidColorBrush muted = new SolidColorBrush(ThemeColor("Muted"));
            ChartsNavText.Foreground = charts ? accent : muted;
            ChartsNavIcon.Foreground = ChartsNavText.Foreground;
            AdvancedNavText.Foreground = advanced ? accent : muted;
            AdvancedNavIcon.Foreground = AdvancedNavText.Foreground;
            ThemesNavText.Foreground = themes ? accent : muted;
            ThemesNavIcon.Foreground = ThemesNavText.Foreground;
            HelpNavText.Foreground = help ? accent : muted;
            HelpNavIcon.Foreground = HelpNavText.Foreground;
            ChartsNavIndicator.Visibility = charts ? Visibility.Visible : Visibility.Collapsed;
            AdvancedNavIndicator.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
            ThemesNavIndicator.Visibility = themes ? Visibility.Visible : Visibility.Collapsed;
            HelpNavIndicator.Visibility = help ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshDevices_Click(object sender, RoutedEventArgs e)
        {
            RefreshConnectedDevices();
        }

        private void ShowIgnoredDevicesCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (settings != null) RefreshConnectedDevices();
        }

        private void SaveIgnoredDevicePreferences()
        {
            SaveReimaginedPreferences();
        }

        private void SaveReimaginedPreferences()
        {
            string path = IOPath.Combine(rootDirectory, ".reimagined.config");
            JObject preferences = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject();
            preferences["Language"] = currentLanguage;
            preferences["Theme"] = currentTheme;
            preferences["AutoCheckUpdates"] = autoCheckUpdates;
            preferences["LutChartViewRange"] = manualLutChartInputMaximum;
            preferences["IgnoredDeviceIds"] = new JArray(ignoredDeviceIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase));
            preferences["GlobalProfileHotkeyEnabled"] = globalHotkeyEnabled;
            preferences["GlobalProfileHotkey"] = GlobalHotkeyService.Format(globalHotkeyDigit);
            SettingsStore.WriteTextAtomically(path, preferences.ToString(Formatting.None));
        }

        private void RefreshConnectedDevices()
        {
            if (DetectedDevicesPanel == null || DeviceScanStatusText == null) return;
            DetectedDevicesPanel.Children.Clear();
            try
            {
                List<DetectedMouseDevice> allDevices = EnumerateMouseDevices();
                int ignoredCount = allDevices.Count(device => device.IsIgnored);
                bool showIgnored = ShowIgnoredDevicesCheck != null && ShowIgnoredDevicesCheck.IsChecked == true;
                List<DetectedMouseDevice> devices = showIgnored ? allDevices : allDevices.Where(device => !device.IsIgnored).ToList();
                DeviceScanStatusText.Text = currentLanguage == "pt-BR"
                    ? allDevices.Count.ToString(CultureInfo.InvariantCulture) + " interface(s) com capacidade de mouse • " + ignoredCount.ToString(CultureInfo.InvariantCulture) + " ignorada(s)"
                    : allDevices.Count.ToString(CultureInfo.InvariantCulture) + " mouse-capable interface(s) • " + ignoredCount.ToString(CultureInfo.InvariantCulture) + " ignored";
                DeviceScanStatusText.Foreground = new SolidColorBrush(allDevices.Count == 0 ? Color.FromRgb(255, 188, 82) : Color.FromRgb(32, 197, 107));

                if (devices.Count == 0)
                {
                    Border empty = CreateDeviceCard();
                    empty.Child = new TextBlock
                    {
                        Text = allDevices.Count == 0 ? T("No mouse devices were detected.") : T("All detected devices are ignored."),
                        Foreground = new SolidColorBrush(Color.FromRgb(147, 162, 184))
                    };
                    DetectedDevicesPanel.Children.Add(empty);
                    return;
                }

                for (int i = 0; i < devices.Count; i++)
                    DetectedDevicesPanel.Children.Add(CreateDeviceCard(devices[i]));
            }
            catch (Exception ex)
            {
                DeviceScanStatusText.Text = T("Detection failed") + ": " + ex.Message;
                DeviceScanStatusText.Foreground = new SolidColorBrush(Color.FromRgb(255, 91, 106));
            }
        }

        private List<DetectedMouseDevice> EnumerateMouseDevices()
        {
            List<DetectedMouseDevice> result = new List<DetectedMouseDevice>();
            foreach (var originalDevice in DriverClient.GetDevices())
            {
                if (originalDevice == null || String.IsNullOrWhiteSpace(originalDevice.id)) continue;
                JObject configured = ProfileService.FindDeviceSettings(settings, originalDevice.id);
                result.Add(new DetectedMouseDevice
                {
                    DevicePath = originalDevice.id.Trim(),
                    HardwareId = ExtractHardwareId(originalDevice.id),
                    DisplayName = String.IsNullOrWhiteSpace(originalDevice.name) ? originalDevice.id.Trim() : originalDevice.name.Trim(),
                    HasSpecificConfiguration = configured != null,
                    ConfiguredProfile = configured == null || configured["profile"] == null ? null : configured["profile"].ToString(),
                    IsIgnored = ignoredDeviceIds.Contains(originalDevice.id.Trim())
                });
            }
            return result.OrderBy(device => device.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static string ExtractHardwareId(string devicePath)
        {
            string upper = (devicePath ?? String.Empty).ToUpperInvariant();
            int vid = upper.IndexOf("VID_", StringComparison.Ordinal);
            int pid = upper.IndexOf("PID_", StringComparison.Ordinal);
            if (vid >= 0 && vid + 8 <= upper.Length && pid >= 0 && pid + 8 <= upper.Length)
                return upper.Substring(vid, 8) + " / " + upper.Substring(pid, 8);
            if (String.IsNullOrWhiteSpace(upper)) return "RAW INPUT";
            int separator = upper.IndexOf('\\');
            return separator > 0 ? upper.Substring(0, separator) : upper;
        }

        private static Border CreateDeviceCard()
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(11, 23, 40)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(32, 51, 79)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 9)
            };
        }

        private Border CreateDeviceCard(DetectedMouseDevice device)
        {
            Border card = CreateDeviceCard();
            card.ToolTip = device.DevicePath;
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });

            Border icon = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(Color.FromRgb(18, 62, 99)),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = "●",
                    Foreground = new SolidColorBrush(Color.FromRgb(21, 148, 251)),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            StackPanel details = new StackPanel();
            details.Children.Add(new TextBlock
            {
                Text = device.DisplayName,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(231, 237, 246))
            });
            details.Children.Add(new TextBlock
            {
                Text = device.HardwareId,
                Foreground = new SolidColorBrush(Color.FromRgb(147, 162, 184)),
                FontSize = 12,
                Margin = new Thickness(0, 3, 0, 0)
            });
            details.Children.Add(new TextBlock
            {
                Text = T("Device identifier") + ": " + device.DevicePath,
                Foreground = new SolidColorBrush(Color.FromRgb(96, 115, 142)),
                FontSize = 10,
                Margin = new Thickness(0, 3, 8, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = device.DevicePath
            });
            Grid.SetColumn(details, 1);
            grid.Children.Add(details);

            StackPanel status = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            status.Children.Add(new TextBlock
            {
                Text = T("Connected"),
                Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107)),
                HorizontalAlignment = HorizontalAlignment.Right,
                FontWeight = FontWeights.SemiBold
            });
            status.Children.Add(new TextBlock
            {
                Text = device.IsIgnored ? T("Ignored in this app") : device.HasSpecificConfiguration
                    ? T("Assigned profile") + ": " + device.ConfiguredProfile
                    : T("Uses default settings"),
                Foreground = new SolidColorBrush(device.IsIgnored ? Color.FromRgb(255, 188, 82) : device.HasSpecificConfiguration ? Color.FromRgb(21, 148, 251) : Color.FromRgb(147, 162, 184)),
                HorizontalAlignment = HorizontalAlignment.Right,
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            });

            DeviceAssociationContext context = new DeviceAssociationContext { Device = device };
            if (device.IsIgnored)
            {
                card.Opacity = 0.78;
                Button restore = new Button
                {
                    Content = T("Restore Device"),
                    Height = 32,
                    FontSize = 12,
                    Margin = new Thickness(0, 8, 0, 0),
                    Tag = context,
                    Style = (Style)FindResource("ModernButton")
                };
                restore.Click += RestoreIgnoredDevice_Click;
                status.Children.Add(restore);
                Grid.SetColumn(status, 2);
                grid.Children.Add(status);
                card.Child = grid;
                return card;
            }

            ComboBox profileSelector = new ComboBox { Height = 34, Margin = new Thickness(0, 7, 0, 6) };
            JArray profiles = settings == null ? null : settings["profiles"] as JArray;
            if (profiles != null)
            {
                foreach (JObject profile in profiles.OfType<JObject>())
                    if (profile["name"] != null) profileSelector.Items.Add(profile["name"].ToString());
            }
            string preferredProfile = device.HasSpecificConfiguration ? device.ConfiguredProfile :
                (ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString());
            profileSelector.SelectedIndex = Math.Max(0, profileSelector.Items.IndexOf(preferredProfile));
            status.Children.Add(profileSelector);

            context.ProfileSelector = profileSelector;
            Grid actionRow = new Grid();
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());
            Button associate = new Button
            {
                Content = T("Associate Profile"),
                Height = 32,
                FontSize = 12,
                Tag = context,
                Style = (Style)FindResource("AccentButton")
            };
            associate.Click += AssociateDeviceProfile_Click;
            actionRow.Children.Add(associate);
            Button secondary = new Button
            {
                Content = T(device.HasSpecificConfiguration ? "Use Default" : "Not a Mouse"),
                Height = 32,
                FontSize = 12,
                Tag = context,
                Style = (Style)FindResource("ModernButton")
            };
            if (device.HasSpecificConfiguration) secondary.Click += UseDefaultDeviceSettings_Click;
            else secondary.Click += IgnoreDevice_Click;
            Grid.SetColumn(secondary, 2);
            actionRow.Children.Add(secondary);
            status.Children.Add(actionRow);
            Grid.SetColumn(status, 2);
            grid.Children.Add(status);
            card.Child = grid;
            return card;
        }

        private void AssociateDeviceProfile_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null || context.ProfileSelector == null || context.ProfileSelector.SelectedItem == null) return;
            string profileName = context.ProfileSelector.SelectedItem.ToString();
            string question = currentLanguage == "pt-BR"
                ? "Confirme que \"" + context.Device.DisplayName + "\" é um mouse físico.\n\nAssociar o perfil \"" + profileName + "\" a este dispositivo?"
                : "Confirm that \"" + context.Device.DisplayName + "\" is a physical mouse.\n\nAssociate profile \"" + profileName + "\" with this device?";
            if (MessageBox.Show(this, question, T("Device Association"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SaveDeviceAssociation(context.Device, profileName, false);
        }

        private void UseDefaultDeviceSettings_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null) return;
            string question = currentLanguage == "pt-BR"
                ? "Remover a associação específica de \"" + context.Device.DisplayName + "\" e voltar às configurações padrão?"
                : "Remove the specific association for \"" + context.Device.DisplayName + "\" and return to default settings?";
            if (MessageBox.Show(this, question, T("Device Association"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SaveDeviceAssociation(context.Device, null, true);
        }

        private void IgnoreDevice_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null) return;
            string question = currentLanguage == "pt-BR"
                ? "Marcar \"" + context.Device.DisplayName + "\" como não sendo mouse e ocultar este dispositivo da lista?\n\nIsso altera somente a interface e não modifica o driver."
                : "Mark \"" + context.Device.DisplayName + "\" as not a mouse and hide it from the list?\n\nThis changes only the interface and does not modify the driver.";
            if (MessageBox.Show(this, question, T("Connected Devices"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            ignoredDeviceIds.Add(context.Device.DevicePath);
            SaveIgnoredDevicePreferences();
            RefreshConnectedDevices();
        }

        private void RestoreIgnoredDevice_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null) return;
            ignoredDeviceIds.Remove(context.Device.DevicePath);
            SaveIgnoredDevicePreferences();
            RefreshConnectedDevices();
        }

        private async void SaveDeviceAssociation(DetectedMouseDevice device, string profileName, bool removeAssociation)
        {
            string backupPath = null;
            try
            {
                EnsureDriverIdle();
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                if (!ProfileService.SetDeviceAssociation(edited, device.DevicePath, device.DisplayName, profileName, removeAssociation))
                {
                    settings = edited;
                    RefreshConnectedDevices();
                    SetAdvancedDriverStatus("Device returned to default settings", true);
                    return;
                }
                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "device-association-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe retornou o código {0}.");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                RefreshConnectedDevices();
                UpdateProfileAssignmentNotice();
                SetAdvancedDriverStatus(removeAssociation ? "Device returned to default settings" : "Device profile applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                settings = JObject.Parse(File.ReadAllText(settingsPath));
                RefreshConnectedDevices();
                UpdateProfileAssignmentNotice();
                SetAdvancedDriverStatus("Device association was not applied", false);
                MessageBox.Show(this, ProfileErrorMessage(ex), T("Device Association"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void LoadAdvancedSettings()
        {
            if (settings == null) return;
            JObject device = settings["defaultDeviceConfig"] as JObject;
            if (device != null)
            {
                DeviceDpiBox.Text = GetDouble(device, "DPI (normalizes input speed unit: counts/ms -> in/s)", 0).ToString("0", CultureInfo.InvariantCulture);
                DevicePollRateBox.Text = GetDouble(device, "Polling rate Hz (keep at 0 for automatic adjustment)", 0).ToString("0", CultureInfo.InvariantCulture);
                ConstantIntervalCheck.IsChecked = device["Use constant time interval based on polling rate"] != null && device["Use constant time interval based on polling rate"].Value<bool>();
                DisableDefaultDeviceCheck.IsChecked = device["disable"] != null && device["disable"].Value<bool>();
            }
            if (LutChartViewRangeBox != null) LutChartViewRangeBox.Text = FormatNumber(manualLutChartInputMaximum);

            JArray profiles = settings["profiles"] as JArray;
            int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
            if (profiles == null || index < 0 || index >= profiles.Count) return;
            JObject profile = profiles[index] as JObject;
            if (profile == null) return;
            AxisLeftRightBox.Text = FormatNumber(GetDouble(profile, "L/R output DPI ratio (left sens multiplier)", 1));
            AxisUpDownBox.Text = FormatNumber(GetDouble(profile, "U/D output DPI ratio (up sens multiplier)", 1));
            AxisSnapBox.Text = FormatNumber(GetDouble(profile, "Degrees of angle snapping", 0));
            JObject speedCalculation = profile["Input speed calculation parameters"] as JObject;
            InputSmoothingBox.Text = FormatNumber(GetDouble(speedCalculation, "Time in ms after which an input is weighted at half its original value.", 0));
            SensitivitySmoothingBox.Text = FormatNumber(GetDouble(speedCalculation, "Time in ms after which scale is weighted at half its original value.", 0));
            OutputSmoothingBox.Text = FormatNumber(GetDouble(speedCalculation, "Time in ms after which an output is weighted at half its original value.", 0));
            InputSpeedCapBox.Text = FormatNumber(GetDouble(profile, "Input Speed Cap", 0));
            DrawSmoothingPreview();
            DrawAxisPreview();
        }

        private int ReadWholeNumber(TextBox box, string label)
        {
            double value = ReadNumber(box, label);
            if (Math.Abs(value - Math.Round(value)) > 0.000001)
                throw new InvalidDataException(String.Format(T("{0} must be an integer."), T(label)));
            if (value < Int32.MinValue || value > Int32.MaxValue)
                throw new InvalidDataException(String.Format(T("{0} is outside the allowed range."), T(label)));
            return (int)Math.Round(value);
        }

        private string WriterBusyMessage
        {
            get
            {
                return IsPortugueseLanguage
                    ? "Uma operação do driver já está em andamento. Aguarde a conclusão."
                    : "A driver operation is already in progress. Please wait for it to finish.";
            }
        }

        private string ProfileErrorMessage(Exception error)
        {
            return error is ProfileRuleException ? T(error.Message) : error.Message;
        }

        private void SetAdvancedDriverStatus(string text, bool success)
        {
            Color color = success ? Color.FromRgb(32, 197, 107) : Color.FromRgb(255, 91, 106);
            AdvancedDriverStatus.Text = T(text);
            AdvancedDriverStatus.Foreground = new SolidColorBrush(color);
            AdvancedStatusDot.Fill = new SolidColorBrush(color);
        }

        private void CreateCleanProfile_Click(object sender, RoutedEventArgs e)
        {
            CreateOrDuplicateProfile(false);
        }

        private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
        {
            CreateOrDuplicateProfile(true);
        }

        private async void RenameProfile_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureDriverIdle();
                if (String.IsNullOrWhiteSpace(previousProfile))
                    throw new InvalidDataException(T("The selected profile was not found."));

                string newName = ProfileService.NormalizeName(NewProfileNameBox.Text);
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                string oldName;
                int associationCount = ProfileService.RenameProfile(edited, ProfileBox.SelectedIndex, newName, out oldName);

                string associationNote = associationCount == 0
                    ? String.Empty
                    : (currentLanguage == "pt-BR"
                        ? "\n\n" + associationCount + " associação(ões) de dispositivo também será(ão) atualizada(s)."
                        : "\n\n" + associationCount + " device association(s) will also be updated.");
                string confirmation = currentLanguage == "pt-BR"
                    ? "Renomear o perfil \"" + oldName + "\" para \"" + newName + "\"?" + associationNote
                    : "Rename profile \"" + oldName + "\" to \"" + newName + "\"?" + associationNote;
                if (MessageBox.Show(this, confirmation, T("Profile Management"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-rename-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe returned code {0}.");

                NewProfileNameBox.Clear();
                LoadSettings(newName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile renamed", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath))
                {
                    File.Copy(backupPath, settingsPath, true);
                    try { driverClient.WriteSettings(); } catch { }
                }
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile operation failed", false);
                MessageBox.Show(this, ProfileErrorMessage(ex), T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureDriverIdle();
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                string replacementName = ReplacementProfileBox.SelectedItem == null ? null : ReplacementProfileBox.SelectedItem.ToString();
                string deletedName;
                int associationCount = ProfileService.DeleteProfile(edited, ProfileBox.SelectedIndex, replacementName, out deletedName);
                string associationNote = associationCount == 0
                    ? String.Empty
                    : (currentLanguage == "pt-BR"
                        ? "\n\n" + associationCount + " associação(ões) de dispositivo será(ão) movida(s) para \"" + replacementName + "\"."
                        : "\n\n" + associationCount + " device association(s) will be moved to \"" + replacementName + "\".");
                string confirmation = currentLanguage == "pt-BR"
                    ? "Excluir permanentemente o perfil \"" + deletedName + "\"?\n\nPerfil substituto: \"" + replacementName + "\"." + associationNote
                    : "Permanently delete profile \"" + deletedName + "\"?\n\nReplacement profile: \"" + replacementName + "\"." + associationNote;
                if (MessageBox.Show(this, confirmation, T("Profile Management"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-delete-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe returned code {0}.");

                NewProfileNameBox.Clear();
                LoadSettings(replacementName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile deleted", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath))
                {
                    File.Copy(backupPath, settingsPath, true);
                    try { driverClient.WriteSettings(); } catch { }
                }
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile operation failed", false);
                MessageBox.Show(this, ProfileErrorMessage(ex), T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ExportProfile_Click(object sender, RoutedEventArgs e)
        {
            ExportProfiles(ProfileBox.SelectedIndex);
        }

        private void ExportAllProfiles_Click(object sender, RoutedEventArgs e)
        {
            ExportProfiles(null);
        }

        private void ExportProfiles(int? selectedIndex)
        {
            try
            {
                string profileName;
                string exported = ProfileService.ExportProfiles(settings, selectedIndex, out profileName);
                SaveFileDialog dialog = new SaveFileDialog
                {
                    Title = T(selectedIndex.HasValue ? "Export Selected" : "Export All Profiles"),
                    Filter = T("JSON files (*.json)") + "|*.json",
                    DefaultExt = ".json",
                    AddExtension = true,
                    OverwritePrompt = true,
                    FileName = selectedIndex.HasValue
                        ? ProfileService.MakeSafeFileName(profileName) + ".rawaccel-profile.json"
                        : "RawAccelReimagined.profiles.json"
                };
                if (dialog.ShowDialog(this) != true) return;
                if (String.Equals(IOPath.GetFullPath(dialog.FileName), settingsPath, StringComparison.OrdinalIgnoreCase))
                    throw new ProfileRuleException("Export cannot overwrite the application's settings.json.");
                File.WriteAllText(dialog.FileName, exported);
                SetAdvancedDriverStatus(selectedIndex.HasValue ? "Profile exported" : "Profiles exported", true);
                string message = selectedIndex.HasValue
                    ? String.Format(T("Profile \"{0}\" exported to:"), profileName)
                    : T("Profiles exported to:");
                message += "\n" + dialog.FileName;
                MessageBox.Show(this, message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Profile export failed", false);
                MessageBox.Show(this, ProfileErrorMessage(ex), T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void ImportProfile_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureDriverIdle();
                OpenFileDialog dialog = new OpenFileDialog
                {
                    Title = T("Import Profile"),
                    Filter = T("JSON files (*.json)") + "|*.json",
                    DefaultExt = ".json",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (dialog.ShowDialog(this) != true) return;
                EnsureDriverIdle();
                string json = ProfileService.ReadProfileFile(dialog.FileName);
                string currentSettings = File.ReadAllText(settingsPath);
                ProfileImport import = ProfileService.PrepareImport(JObject.Parse(currentSettings), json, NewProfileNameBox.Text,
                    candidate => DriverClient.ValidateSettings(candidate, T("The original engine rejected the configuration.")));

                string targetName = import.Names[0];
                string question = import.Names.Count == 1
                    ? String.Format(T("Import profile \"{0}\"?"), targetName)
                    : String.Format(T("Import {0} profiles?"), import.Names.Count);
                string confirmation = question + "\n" + String.Format(T("Raw Accel version in file: {0}."), import.SourceVersion) +
                    "\n\n" + T("Existing profiles will not be overwritten. No devices will be imported.");
                if (MessageBox.Show(this, confirmation, T("Profile Management"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                EnsureDriverIdle();
                if (!String.Equals(File.ReadAllText(settingsPath), currentSettings, StringComparison.Ordinal))
                    throw new ProfileRuleException("Settings changed during import. Please try again.");
                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                string newBackup = IOPath.Combine(backupDirectory, "profile-import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, newBackup, false);
                backupPath = newBackup;
                SettingsStore.WriteTextAtomically(settingsPath, import.Settings.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe returned code {0}.");

                NewProfileNameBox.Clear();
                LoadSettings(targetName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus(import.Names.Count == 1 ? "Profile imported" : "Profiles imported", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath))
                {
                    File.Copy(backupPath, settingsPath, true);
                    try { driverClient.WriteSettings(); } catch { }
                    LoadSettings(previousProfile);
                    LoadAdvancedSettings();
                    RefreshConnectedDevices();
                }
                SetAdvancedDriverStatus("Profile import failed", false);
                MessageBox.Show(this, ProfileErrorMessage(ex), T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void CreateOrDuplicateProfile(bool duplicateSelected)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureDriverIdle();
                string newName = ProfileService.NormalizeName(NewProfileNameBox.Text);
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                int? sourceIndex = duplicateSelected ? Math.Max(0, ProfileBox.SelectedIndex) : (int?)null;
                ProfileService.CreateProfile(edited, newName, sourceIndex, DriverClient.GetDefaultSettings);

                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-management-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe retornou o código {0}.");

                NewProfileNameBox.Clear();
                LoadSettings(newName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus(duplicateSelected ? "Profile duplicated" : "Profile created", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                SetAdvancedDriverStatus("Profile operation failed", false);
                MessageBox.Show(this, ProfileErrorMessage(ex), T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void ApplyDeviceSettings_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            try
            {
                EnsureDriverIdle();
                int dpi = ReadWholeNumber(DeviceDpiBox, "Mouse DPI");
                int pollingRate = ReadWholeNumber(DevicePollRateBox, "Polling Rate");
                if (dpi < 0 || (dpi > 0 && dpi < 50) || dpi > 100000)
                    throw new InvalidDataException(T("Mouse DPI must be 0 or between 50 and 100000."));
                if (pollingRate != 0 && (pollingRate < 125 || pollingRate > 8000))
                    throw new InvalidDataException(T("Polling Rate must be 0 or between 125 and 8000 Hz."));
                if (ConstantIntervalCheck.IsChecked == true && pollingRate == 0)
                    throw new InvalidDataException(T("Enter a Polling Rate to use a constant interval."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JObject device = edited["defaultDeviceConfig"] as JObject;
                if (device == null) throw new InvalidDataException(T("defaultDeviceConfig was not found."));
                device["disable"] = DisableDefaultDeviceCheck.IsChecked == true;
                device["Use constant time interval based on polling rate"] = ConstantIntervalCheck.IsChecked == true;
                device["DPI (normalizes input speed unit: counts/ms -> in/s)"] = dpi;
                device["Polling rate Hz (keep at 0 for automatic adjustment)"] = pollingRate;

                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "device-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe retornou o código {0}.");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                LoadAdvancedSettings();
                SetAdvancedDriverStatus("Device settings applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                SetAdvancedDriverStatus("Device settings were not applied", false);
                MessageBox.Show(ex.Message, T("Device & Input"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetDeviceSettings_Click(object sender, RoutedEventArgs e)
        {
            settings = JObject.Parse(File.ReadAllText(settingsPath));
            LoadAdvancedSettings();
            SetAdvancedDriverStatus("Values reloaded from settings.json", true);
        }

        private async void ApplySmoothingSettings_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            try
            {
                EnsureDriverIdle();
                double inputSmoothing = ReadNumber(InputSmoothingBox, "Input Smoothing (ms)");
                double sensitivitySmoothing = ReadNumber(SensitivitySmoothingBox, "Sensitivity Smoothing (ms)");
                double outputSmoothing = ReadNumber(OutputSmoothingBox, "Output Smoothing (ms)");
                double inputSpeedCap = ReadNumber(InputSpeedCapBox, "Input Speed Cap");

                if (inputSmoothing < 0 || inputSmoothing > 100 || sensitivitySmoothing < 0 || sensitivitySmoothing > 100 || outputSmoothing < 0 || outputSmoothing > 100)
                    throw new InvalidDataException(T("Smoothing values must be between 0 and 100 ms."));
                if (inputSpeedCap < 0 || (inputSpeedCap > 0 && inputSpeedCap < 0.10) || inputSpeedCap > 1000)
                    throw new InvalidDataException(T("Input Speed Cap must be 0 or between 0.10 and 1000.00 counts/ms."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));
                JObject profile = profiles[index] as JObject;
                if (profile == null) throw new InvalidDataException(T("The selected profile was not found."));
                JObject speedCalculation = profile["Input speed calculation parameters"] as JObject;
                if (speedCalculation == null)
                    throw new InvalidDataException(T("Input speed calculation parameters were not found."));

                speedCalculation["Time in ms after which an input is weighted at half its original value."] = inputSmoothing;
                speedCalculation["Time in ms after which scale is weighted at half its original value."] = sensitivitySmoothing;
                speedCalculation["Time in ms after which an output is weighted at half its original value."] = outputSmoothing;
                profile["Input Speed Cap"] = inputSpeedCap;

                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "smoothing-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe retornou o código {0}.");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                LoadAdvancedSettings();
                SetAdvancedDriverStatus("Smoothing settings applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                SetAdvancedDriverStatus("Smoothing settings were not applied", false);
                MessageBox.Show(ex.Message, T("Smoothing & Stability"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetSmoothingSettings_Click(object sender, RoutedEventArgs e)
        {
            settings = JObject.Parse(File.ReadAllText(settingsPath));
            LoadAdvancedSettings();
            SetAdvancedDriverStatus("Values reloaded from settings.json", true);
        }

        private async void ApplyAxisSettings_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            try
            {
                EnsureDriverIdle();
                double leftRightRatio = ReadNumber(AxisLeftRightBox, "Left / Right Ratio");
                double upDownRatio = ReadNumber(AxisUpDownBox, "Up / Down Ratio");
                double angleSnapping = ReadNumber(AxisSnapBox, "Angle Snapping (degrees)");

                if (leftRightRatio < 0.10 || leftRightRatio > 10.00 || upDownRatio < 0.10 || upDownRatio > 10.00)
                    throw new InvalidDataException(T("Directional ratios must be between 0.10 and 10.00."));
                if (angleSnapping < 0.00 || angleSnapping > 45.00)
                    throw new InvalidDataException(T("Angle Snapping must be between 0 and 45 degrees."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));
                JObject profile = profiles[index] as JObject;
                if (profile == null) throw new InvalidDataException(T("The selected profile was not found."));

                profile["L/R output DPI ratio (left sens multiplier)"] = leftRightRatio;
                profile["U/D output DPI ratio (up sens multiplier)"] = upDownRatio;
                profile["Degrees of angle snapping"] = angleSnapping;

                DriverClient.ValidateSettings(edited, T("The original engine rejected the configuration."));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "axis-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe retornou o código {0}.");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                LoadProfile(index);
                LoadAdvancedSettings();
                SetAdvancedDriverStatus("Axis settings applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                SetAdvancedDriverStatus("Axis settings were not applied", false);
                MessageBox.Show(ex.Message, T("Directional Adjustments (Advanced)"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetAxisSettings_Click(object sender, RoutedEventArgs e)
        {
            settings = JObject.Parse(File.ReadAllText(settingsPath));
            int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
            LoadProfile(index);
            LoadAdvancedSettings();
            SetAdvancedDriverStatus("Values reloaded from settings.json", true);
        }

        private void TestDriver_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                bool active = DriverClient.HasActiveProfiles();
                SetAdvancedDriverStatus(active ? "Connected — acceleration active" : "Connected — acceleration disabled", true);
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Driver communication failed", false);
                MessageBox.Show(ex.Message, T("Driver Control"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ApplyCurrentProfile_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                EnsureDriverIdle();
                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, "writer.exe retornou o código {0}.");
                SetAdvancedDriverStatus("Connected — saved configuration reapplied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Profile apply failed", false);
                MessageBox.Show(ex.Message, T("Driver Control"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DisableAcceleration_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                EnsureDriverIdle();
                DriverClient.Deactivate();
                UpdateTrayProfileTooltip(null);
                SetAdvancedDriverStatus("Connected — acceleration disabled", true);
                DriverStatus.Text = T("Disabled");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Could not disable acceleration", false);
                MessageBox.Show(ex.Message, T("Driver Control"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private JObject CreateEditedSettings()
        {
            JObject edited = (JObject)settings.DeepClone();
            JArray profiles = (JArray)edited["profiles"];
            int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
            JObject profile = (JObject)profiles[index];
            JObject accel = (JObject)profile["Whole or horizontal accel parameters"];
            JObject domain = (JObject)profile["Stretches domain for horizontal vs vertical inputs"];
            JObject range = (JObject)profile["Stretches accel range for horizontal vs vertical inputs"];

            profile["Output DPI"] = ReadNumber(SensBox, "Sens Multiplier") * 1000.0;
            profile["Y/X output DPI ratio (vertical sens multiplier)"] = ReadNumber(RatioBox, "Y / X Ratio");
            profile["Degrees of rotation"] = ReadNumber(RotationBox, "Rotation");
            string selectedMode = SelectedMode();
            accel["mode"] = selectedMode;
            if (String.Equals(selectedMode, "natural", StringComparison.OrdinalIgnoreCase))
            {
                accel["Gain / Velocity"] = GainToggle.IsChecked == true;
                accel["decayRate"] = ReadNumber(DecayBox, "Decay Rate");
                accel["inputOffset"] = ReadNumber(OffsetBox, "Input Offset");
                accel["limit"] = ReadNumber(LimitBox, "Limit");
            }
            else if (String.Equals(selectedMode, "classic", StringComparison.OrdinalIgnoreCase))
            {
                double acceleration = ReadNumber(ClassicAccelerationBox, "Acceleration Rate");
                double exponent = ReadNumber(ClassicExponentBox, "Classic Exponent");
                double offset = ReadNumber(ClassicOffsetBox, "Input Offset");
                double capInput = ReadNumber(ClassicCapInputBox, "Input Cap");
                double capOutput = ReadNumber(ClassicCapOutputBox, "Output Cap");
                if (acceleration < 0 || exponent <= 0 || offset < 0 || capInput < 0 || capOutput < 0)
                    throw new InvalidDataException(T("Classic parameters cannot be negative, and the exponent must be greater than zero."));
                accel["Gain / Velocity"] = ClassicGainToggle.IsChecked == true;
                accel["acceleration"] = acceleration;
                accel["exponentClassic"] = exponent;
                accel["inputOffset"] = offset;
                JObject cap = accel["Cap / Jump"] as JObject;
                if (cap == null)
                {
                    cap = new JObject();
                    accel["Cap / Jump"] = cap;
                }
                cap["x"] = capInput;
                cap["y"] = capOutput;
                accel["Cap mode"] = SelectedCapMode(ClassicCapModeBox);
            }
            else if (String.Equals(selectedMode, "lut", StringComparison.OrdinalIgnoreCase))
            {
                if (lutWorkingPoints.Count < 2)
                    throw new InvalidDataException(T("The configuration was rejected by the original Raw Accel engine."));
                JArray data = new JArray();
                foreach (Point point in lutWorkingPoints)
                {
                    data.Add(point.X);
                    data.Add(point.Y);
                }
                accel["data"] = data;
            }
            else WriteAdditionalCurveValues(accel, selectedMode);
            if (domain != null) domain["y"] = ReadNumber(AnisotropyBox, "Anisotropy");
            if (range != null) range["y"] = ReadNumber(VerticalRangeBox, "Vertical Accel Strength");
            return edited;
        }

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                EnsureDriverIdle();
                bool applyingLut = String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase);
                if (applyingLut && !TryUseTypedLutPoints(false))
                    throw new InvalidDataException(T("Invalid LUT points. Use x,y;x,y with at least two points in ascending input-speed order."));
                List<Point> appliedLutPoints = applyingLut
                    ? lutWorkingPoints.Select(point => new Point(point.X, point.Y)).ToList()
                    : null;
                int appliedLutSelection = selectedLutPointIndex;
                int appliedProfileIndex = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                JObject edited = CreateEditedSettings();
                string rejection = T("The configuration was rejected by the original Raw Accel engine.");
                if (additionalCurveEditors.ContainsKey(SelectedMode()))
                    SampleEditedCurve(edited, appliedProfileIndex, GetChartInputMaximum());
                else
                    DriverClient.ValidateSettings(edited, rejection);
                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                string backupPath = IOPath.Combine(backupDirectory, "settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                if (applyingLut)
                    VerifySavedLutPoints(settingsPath, appliedProfileIndex, appliedLutPoints);

                int exitCode = await driverClient.WriteSettingsAsync(WriterBusyMessage);
                DriverClient.CheckWriterExitCode(exitCode, IsPortugueseLanguage
                    ? "writer.exe retornou o código {0}."
                    : "writer.exe returned code {0}.");

                string selectedName = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
                LoadSettings(selectedName);
                if (applyingLut && String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase))
                {
                    lutWorkingPoints.Clear();
                    lutWorkingPoints.AddRange(appliedLutPoints);
                    selectedLutPointIndex = appliedLutSelection >= 0 && appliedLutSelection < lutWorkingPoints.Count
                        ? appliedLutSelection
                        : -1;
                    activeLutPointIndex = -1;
                    UpdateLutPointsDisplay();
                    DrawChart();
                }
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                DriverStatus.Text = T("Apply failed");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                MessageBox.Show(T("No configuration was applied.") + "\n\n" + ex.Message,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void VerifySavedLutPoints(string path, int profileIndex, IList<Point> expectedPoints)
        {
            JObject saved = JObject.Parse(File.ReadAllText(path));
            JArray profiles = saved["profiles"] as JArray;
            JObject profile = profiles != null && profileIndex >= 0 && profileIndex < profiles.Count
                ? profiles[profileIndex] as JObject
                : null;
            JObject accel = profile == null ? null : profile["Whole or horizontal accel parameters"] as JObject;
            JArray data = accel == null ? null : accel["data"] as JArray;
            if (data == null || data.Count != expectedPoints.Count * 2)
                throw new InvalidDataException(T("The LUT points could not be persisted correctly."));

            for (int i = 0; i < expectedPoints.Count; i++)
            {
                double savedX;
                double savedY;
                if (!TryReadJsonDouble(data[i * 2], out savedX) ||
                    !TryReadJsonDouble(data[i * 2 + 1], out savedY) ||
                    Math.Abs(savedX - expectedPoints[i].X) > 0.000001 ||
                    Math.Abs(savedY - expectedPoints[i].Y) > 0.000001)
                    throw new InvalidDataException(T("The LUT points could not be persisted correctly."));
            }
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            string selectedName = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            string confirmation = currentLanguage == "pt-BR"
                ? "Restaurar os valores padrão do perfil \"" + selectedName + "\"?\n\nEsta ação altera somente a prévia. O arquivo e o driver só serão modificados se você clicar em Salvar e aplicar."
                : "Restore the default values for profile \"" + selectedName + "\"?\n\nThis changes only the preview. The file and driver will be modified only if you click Save & Apply.";
            if (MessageBox.Show(this, confirmation, T("Restore Defaults"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                JObject defaultJson = DriverClient.GetDefaultSettings();
                JArray defaultProfiles = defaultJson == null ? null : defaultJson["profiles"] as JArray;
                JArray currentProfiles = settings == null ? null : settings["profiles"] as JArray;
                if (defaultProfiles == null || defaultProfiles.Count == 0 || currentProfiles == null || index >= currentProfiles.Count)
                    throw new InvalidDataException(T("The original engine rejected the configuration."));

                JObject previewSettings = (JObject)settings.DeepClone();
                JArray previewProfiles = (JArray)previewSettings["profiles"];
                JObject defaultProfile = (JObject)defaultProfiles[0].DeepClone();
                defaultProfile["name"] = selectedName;
                previewProfiles[index] = defaultProfile;

                JObject savedSettingsReference = settings;
                try
                {
                    settings = previewSettings;
                    LoadProfile(index);
                }
                finally
                {
                    settings = savedSettingsReference;
                }
                UpdateProfileAssignmentNotice();
                DriverStatus.Text = T("Pending — press Save & Apply");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                DrawChart();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, T("Restore Defaults"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ProfileBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!loading && settings != null && ProfileBox.SelectedIndex >= 0)
            {
                LoadProfile(ProfileBox.SelectedIndex);
                LoadAdvancedSettings();
            }
        }

        private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawChart();
        }

        private void AdvancedPreview_ValueChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded || loading) return;
            DrawSmoothingPreview();
            DrawAxisPreview();
        }

        private void SmoothingPreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawSmoothingPreview();
        }

        private void AxisPreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawAxisPreview();
        }

        private static double PreviewNumber(string text, double defaultValue)
        {
            return CurveMath.ParseNumber(text, defaultValue);
        }

        private static double PreviewClamp(double value, double minimum, double maximum)
        {
            return CurveMath.Clamp(value, minimum, maximum);
        }

        private static List<double> SmoothPreviewValues(IList<double> source, double halfLife, double cap)
        {
            return CurveMath.SmoothValues(source, halfLife, cap);
        }

        private void DrawSmoothingPreview()
        {
            if (SmoothingPreviewCanvas == null || SmoothingPreviewCanvas.ActualWidth < 160 || SmoothingPreviewCanvas.ActualHeight < 80) return;
            SmoothingPreviewCanvas.Children.Clear();

            double inputHalfLife = PreviewClamp(PreviewNumber(InputSmoothingBox == null ? null : InputSmoothingBox.Text, 0), 0, 100);
            double scaleHalfLife = PreviewClamp(PreviewNumber(SensitivitySmoothingBox == null ? null : SensitivitySmoothingBox.Text, 0), 0, 100);
            double outputHalfLife = PreviewClamp(PreviewNumber(OutputSmoothingBox == null ? null : OutputSmoothingBox.Text, 0), 0, 100);
            double cap = PreviewClamp(PreviewNumber(InputSpeedCapBox == null ? null : InputSpeedCapBox.Text, 0), 0, 1000);
            List<double> raw = new List<double> { 3, 5, 10, 34, 46, 13, 7, 39, 19, 28, 44, 12 };
            List<double> stabilized = SmoothPreviewValues(raw, inputHalfLife, cap);
            stabilized = SmoothPreviewValues(stabilized, scaleHalfLife, 0);
            stabilized = SmoothPreviewValues(stabilized, outputHalfLife, 0);

            double width = SmoothingPreviewCanvas.ActualWidth;
            double height = SmoothingPreviewCanvas.ActualHeight;
            double left = 8, top = 18, right = 8, bottom = 16;
            double plotWidth = Math.Max(1, width - left - right);
            double plotHeight = Math.Max(1, height - top - bottom);
            double maximum = Math.Max(50, raw.Max() * 1.12);
            if (cap > 0 && cap < 80) maximum = Math.Max(maximum, cap * 1.14);

            for (int i = 0; i <= 4; i++)
            {
                double y = top + plotHeight * i / 4.0;
                AddPreviewLine(SmoothingPreviewCanvas, left, y, left + plotWidth, y, Color.FromRgb(38, 56, 82), 1, true);
            }
            if (cap > 0 && cap < maximum)
            {
                double capY = top + plotHeight - cap / maximum * plotHeight;
                AddPreviewLine(SmoothingPreviewCanvas, left, capY, left + plotWidth, capY, Color.FromRgb(255, 188, 82), 1.2, true);
                AddPreviewText(SmoothingPreviewCanvas, T("Input cap") + " " + FormatNumber(cap), left + 5, Math.Max(1, capY - 16), Color.FromRgb(255, 188, 82), 10);
            }
            AddPreviewSeries(SmoothingPreviewCanvas, raw, left, top, plotWidth, plotHeight, maximum, Color.FromRgb(133, 155, 187), 1.6);
            AddPreviewSeries(SmoothingPreviewCanvas, stabilized, left, top, plotWidth, plotHeight, maximum, Color.FromRgb(33, 185, 255), 2.5);
            AddPreviewText(SmoothingPreviewCanvas, "━ " + T("Raw input"), left, 0, Color.FromRgb(133, 155, 187), 10);
            AddPreviewText(SmoothingPreviewCanvas, "━ " + T("Stabilized response"), left + 108, 0, Color.FromRgb(33, 185, 255), 10);
        }

        private void DrawAxisPreview()
        {
            if (AxisPreviewCanvas == null || AxisPreviewCanvas.ActualWidth < 180 || AxisPreviewCanvas.ActualHeight < 80) return;
            AxisPreviewCanvas.Children.Clear();

            double leftRatio = PreviewClamp(PreviewNumber(AxisLeftRightBox == null ? null : AxisLeftRightBox.Text, 1), 0.1, 10);
            double upRatio = PreviewClamp(PreviewNumber(AxisUpDownBox == null ? null : AxisUpDownBox.Text, 1), 0.1, 10);
            double snapping = PreviewClamp(PreviewNumber(AxisSnapBox == null ? null : AxisSnapBox.Text, 0), 0, 45);
            double width = AxisPreviewCanvas.ActualWidth;
            double height = AxisPreviewCanvas.ActualHeight;
            Point center = new Point(width * 0.27, height * 0.59);
            double baseLength = Math.Min(48, Math.Max(28, height * 0.27));
            double rightLength = AxisArrowLength(1, baseLength);
            double leftLength = AxisArrowLength(leftRatio, baseLength);
            double upLength = AxisArrowLength(upRatio, baseLength);
            double downLength = AxisArrowLength(1, baseLength);
            Color axisColor = Color.FromRgb(33, 185, 255);
            AddPreviewLine(AxisPreviewCanvas, center.X - leftLength, center.Y, center.X + rightLength, center.Y, Color.FromRgb(58, 83, 117), 1, false);
            AddPreviewLine(AxisPreviewCanvas, center.X, center.Y - upLength, center.X, center.Y + downLength, Color.FromRgb(58, 83, 117), 1, false);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X - leftLength, center.Y), axisColor);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X + rightLength, center.Y), axisColor);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X, center.Y - upLength), axisColor);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X, center.Y + downLength), axisColor);
            AddPreviewText(AxisPreviewCanvas, "← " + FormatNumber(leftRatio) + "×", center.X - leftLength - 47, center.Y - 8, axisColor, 11);
            AddPreviewText(AxisPreviewCanvas, "1.00× →", center.X + rightLength + 6, center.Y - 8, axisColor, 11);
            AddPreviewText(AxisPreviewCanvas, "↑ " + FormatNumber(upRatio) + "×", center.X - 18, center.Y - upLength - 19, axisColor, 11);
            AddPreviewText(AxisPreviewCanvas, "1.00× ↓", center.X - 18, center.Y + downLength + 4, axisColor, 11);

            Point exampleCenter = new Point(width * 0.74, height * 0.59);
            double exampleLength = Math.Min(58, Math.Max(38, height * 0.34));
            double angleRadians = 8 * Math.PI / 180.0;
            Point rawEnd = new Point(exampleCenter.X + exampleLength * Math.Cos(angleRadians), exampleCenter.Y - exampleLength * Math.Sin(angleRadians));
            AddPreviewText(AxisPreviewCanvas, T("Example: movement 8° above horizontal"), exampleCenter.X - 72, 0, Color.FromRgb(143, 160, 184), 10);
            AddPreviewLine(AxisPreviewCanvas, exampleCenter.X - 8, exampleCenter.Y, exampleCenter.X + exampleLength + 10, exampleCenter.Y, Color.FromRgb(58, 83, 117), 1, true);
            AddPreviewArrow(AxisPreviewCanvas, exampleCenter, rawEnd, Color.FromRgb(255, 188, 82));
            bool corrected = snapping >= 8;
            if (corrected)
            {
                AddPreviewArrow(AxisPreviewCanvas, exampleCenter, new Point(exampleCenter.X + exampleLength, exampleCenter.Y), Color.FromRgb(33, 185, 255));
                AddPreviewText(AxisPreviewCanvas, T("Corrected to horizontal"), exampleCenter.X - 42, exampleCenter.Y + 25, Color.FromRgb(33, 185, 255), 10);
            }
            else
            {
                AddPreviewText(AxisPreviewCanvas, T("No correction at this angle"), exampleCenter.X - 46, exampleCenter.Y + 25, Color.FromRgb(255, 188, 82), 10);
            }
        }

        private static double AxisArrowLength(double ratio, double baseLength)
        {
            return CurveMath.AxisArrowLength(ratio, baseLength);
        }

        private static void AddPreviewLine(Canvas canvas, double x1, double y1, double x2, double y2, Color color, double thickness, bool dashed)
        {
            Line line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = new SolidColorBrush(color), StrokeThickness = thickness, IsHitTestVisible = false };
            if (dashed) line.StrokeDashArray = new DoubleCollection(new double[] { 2, 4 });
            canvas.Children.Add(line);
        }

        private static void AddPreviewSeries(Canvas canvas, IList<double> values, double left, double top, double width, double height, double maximum, Color color, double thickness)
        {
            if (values == null || values.Count < 2) return;
            Polyline line = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = thickness, IsHitTestVisible = false };
            for (int i = 0; i < values.Count; i++)
            {
                double x = left + width * i / (values.Count - 1.0);
                double y = top + height - PreviewClamp(values[i] / maximum, 0, 1) * height;
                line.Points.Add(new Point(x, y));
            }
            canvas.Children.Add(line);
        }

        private static void AddPreviewArrow(Canvas canvas, Point start, Point end, Color color)
        {
            AddPreviewLine(canvas, start.X, start.Y, end.X, end.Y, color, 2, false);
            Vector direction = start - end;
            if (direction.LengthSquared < 0.1) return;
            direction.Normalize();
            Vector side = new Vector(-direction.Y, direction.X);
            Point wingOne = end + direction * 8 + side * 4;
            Point wingTwo = end + direction * 8 - side * 4;
            AddPreviewLine(canvas, end.X, end.Y, wingOne.X, wingOne.Y, color, 2, false);
            AddPreviewLine(canvas, end.X, end.Y, wingTwo.X, wingTwo.Y, color, 2, false);
        }

        private static void AddPreviewText(Canvas canvas, string text, double left, double top, Color color, double fontSize)
        {
            TextBlock label = new TextBlock { Text = text, Foreground = new SolidColorBrush(color), FontSize = fontSize, IsHitTestVisible = false };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            canvas.Children.Add(label);
        }

        private void ConvertToFreeEdit_Click(object sender, RoutedEventArgs e)
        {
            if (settings == null) return;
            if (MessageBox.Show(this, T("The current curve will be converted to LUT points. Its shape will be preserved approximately, but the original mathematical mode will be replaced. Continue?"),
                T("Free Edit Conversion"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            IList<double> sampled;
            try { sampled = CalculateCurve(DefaultChartInputMaximum); }
            catch (Exception)
            {
                MessageBox.Show(this, T("Curve preview unavailable. Check the curve parameters."),
                    T("Free Edit Conversion"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (sampled == null || sampled.Count < 2) return;
            double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
            PushLutUndoState();
            lutWorkingPoints.Clear();
            for (int i = 0; i <= 8; i++)
            {
                double input = i * 5.0;
                int sampleIndex = Math.Min(sampled.Count - 1, (int)Math.Round((sampled.Count - 1) * input / 40.0));
                double output = input == 0 ? 0 : input * sampled[sampleIndex] / sensitivity;
                lutWorkingPoints.Add(new Point(input, Math.Max(0, output)));
            }
            selectedLutPointIndex = -1;
            SelectMode("lut");
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
        }

        private void AddLutPoint_Click(object sender, RoutedEventArgs e)
        {
            if (lutWorkingPoints.Count < 2) InitializeIdentityLutPoints();
            if (lutWorkingPoints.Count >= MaximumLutPoints) return;
            int gapIndex = 0;
            double largestGap = Double.MinValue;
            for (int i = 0; i < lutWorkingPoints.Count - 1; i++)
            {
                double gap = lutWorkingPoints[i + 1].X - lutWorkingPoints[i].X;
                if (gap > largestGap)
                {
                    largestGap = gap;
                    gapIndex = i;
                }
            }
            if (largestGap < 0.5) return;
            Point first = lutWorkingPoints[gapIndex];
            Point second = lutWorkingPoints[gapIndex + 1];
            PushLutUndoState();
            lutWorkingPoints.Insert(gapIndex + 1, new Point((first.X + second.X) / 2.0, (first.Y + second.Y) / 2.0));
            selectedLutPointIndex = gapIndex + 1;
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
        }

        private void RemoveLutPoint_Click(object sender, RoutedEventArgs e)
        {
            if (selectedLutPointIndex <= 0 || selectedLutPointIndex >= lutWorkingPoints.Count - 1 || lutWorkingPoints.Count <= 2) return;
            PushLutUndoState();
            lutWorkingPoints.RemoveAt(selectedLutPointIndex);
            selectedLutPointIndex = -1;
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
        }

        private void MarkCurvePendingAndRedraw()
        {
            UpdateLutHistoryButtons();
            DriverStatus.Text = T("Pending — press Save & Apply");
            DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            DrawChart();
        }

        private void CurveDragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Ellipse handle = sender as Ellipse;
            string handleName = handle == null ? null : Convert.ToString(handle.Tag);
            if (String.IsNullOrEmpty(handleName)) return;
            if (handleName.StartsWith("lut:", StringComparison.Ordinal))
            {
                int pointIndex;
                if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) ||
                    !Int32.TryParse(handleName.Substring(4), out pointIndex) || pointIndex <= 0 || pointIndex >= lutWorkingPoints.Count) return;
                PushLutUndoState();
                activeCurveHandle = "lut";
                activeLutPointIndex = pointIndex;
                selectedLutPointIndex = pointIndex;
                lutDragStartValue = lutWorkingPoints[pointIndex];
                UpdateLutPointsDisplay();
            }
            else
            {
                activeCurveHandle = handleName;
                if (String.Equals(SelectedMode(), "natural", StringComparison.OrdinalIgnoreCase))
                {
                    curveDragStartValue = handleName == "offset" ? ParseOrDefault(OffsetBox.Text, 0) :
                        handleName == "decay" ? ParseOrDefault(DecayBox.Text, 1) : ParseOrDefault(LimitBox.Text, 1);
                }
                else if (String.Equals(SelectedMode(), "classic", StringComparison.OrdinalIgnoreCase) && handleName.StartsWith("classic-", StringComparison.Ordinal))
                {
                    curveDragStartValue = handleName == "classic-offset" ? ParseOrDefault(ClassicOffsetBox.Text, 0) :
                        handleName == "classic-rate" ? ParseOrDefault(ClassicAccelerationBox.Text, 0.005) :
                        handleName == "classic-exponent" ? ParseOrDefault(ClassicExponentBox.Text, 2) :
                        ParseOrDefault(ClassicCapInputBox.Text, 15);
                    curveDragStartSecondaryValue = ParseOrDefault(ClassicCapOutputBox.Text, 1.5);
                }
                else
                {
                    activeCurveHandle = null;
                    return;
                }
            }
            curveDragStart = e.GetPosition(ChartCanvas);
            lastCurveDragRenderTick = Environment.TickCount;
            ChartCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void ChartCanvas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) || lutWorkingPoints.Count < 2) return;
            Point position = e.GetPosition(ChartCanvas);
            double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
            int nearest = -1;
            double nearestDistance = 22 * 22;
            for (int i = 1; i < lutWorkingPoints.Count; i++)
            {
                Point point = lutWorkingPoints[i];
                if (point.X <= 0 || point.X > chartXMax) continue;
                double ratio = point.Y / point.X * sensitivity;
                double x = chartPlotLeft + point.X / chartXMax * chartPlotWidth;
                double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
                double distance = (position.X - x) * (position.X - x) + (position.Y - y) * (position.Y - y);
                if (distance <= nearestDistance)
                {
                    nearest = i;
                    nearestDistance = distance;
                }
            }
            if (nearest < 0) return;
            PushLutUndoState();
            activeCurveHandle = "lut";
            activeLutPointIndex = nearest;
            selectedLutPointIndex = nearest;
            lutDragStartValue = lutWorkingPoints[nearest];
            curveDragStart = position;
            lastCurveDragRenderTick = Environment.TickCount;
            UpdateLutPointsDisplay();
            ChartCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void ChartCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (String.IsNullOrEmpty(activeCurveHandle) || e.LeftButton != MouseButtonState.Pressed || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            Point position = e.GetPosition(ChartCanvas);
            if (activeCurveHandle == "lut" && activeLutPointIndex > 0 && activeLutPointIndex < lutWorkingPoints.Count)
            {
                double minimumX = lutWorkingPoints[activeLutPointIndex - 1].X + MinimumLutPointGap;
                double maximumX = activeLutPointIndex + 1 < lutWorkingPoints.Count
                    ? lutWorkingPoints[activeLutPointIndex + 1].X - MinimumLutPointGap : chartXMax;
                double input = Math.Max(minimumX, Math.Min(maximumX, (position.X - chartPlotLeft) / chartPlotWidth * chartXMax));
                double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
                double startingRatio = lutDragStartValue.X <= 0 ? sensitivity : lutDragStartValue.Y / lutDragStartValue.X * sensitivity;
                double verticalTravel = position.Y - curveDragStart.Y;
                double responseRange = Math.Max(2, startingRatio * 2.0);
                double ratio = Math.Max(0.01, startingRatio - verticalTravel / chartPlotHeight * responseRange);
                lutWorkingPoints[activeLutPointIndex] = new Point(input, input * ratio / sensitivity);
                UpdateLutPointsDisplay();
            }
            else if (activeCurveHandle == "offset")
            {
                double offset = (position.X - chartPlotLeft) / chartPlotWidth * 40.0;
                OffsetBox.Text = FormatNumber(Math.Max(0, Math.Min(40, offset)));
            }
            else if (activeCurveHandle == "decay")
            {
                double horizontalTravel = position.X - curveDragStart.X;
                double responseWidth = Math.Max(80, chartPlotWidth / 4.0);
                double decay = curveDragStartValue * Math.Exp(-horizontalTravel / responseWidth);
                DecayBox.Text = FormatNumber(Math.Max(0.01, Math.Min(20, decay)));
            }
            else if (activeCurveHandle == "limit")
            {
                double verticalTravel = position.Y - curveDragStart.Y;
                double responseRange = Math.Max(5, curveDragStartValue * 2.0);
                double limit = curveDragStartValue - verticalTravel / chartPlotHeight * responseRange;
                LimitBox.Text = FormatNumber(Math.Max(0, Math.Min(100, limit)));
            }
            else if (activeCurveHandle == "classic-offset")
            {
                double offset = (position.X - chartPlotLeft) / chartPlotWidth * 40.0;
                ClassicOffsetBox.Text = FormatNumber(Math.Max(0, Math.Min(40, offset)));
            }
            else if (activeCurveHandle == "classic-rate")
            {
                double verticalTravel = position.Y - curveDragStart.Y;
                double responseHeight = Math.Max(80, chartPlotHeight / 3.0);
                double rate = Math.Max(0.000001, curveDragStartValue) * Math.Exp(-verticalTravel / responseHeight);
                ClassicAccelerationBox.Text = FormatFlexibleNumber(Math.Max(0.000001, Math.Min(10, rate)));
            }
            else if (activeCurveHandle == "classic-exponent")
            {
                double verticalTravel = position.Y - curveDragStart.Y;
                double exponent = curveDragStartValue + verticalTravel / chartPlotHeight * 6.0;
                ClassicExponentBox.Text = FormatNumber(Math.Max(0.05, Math.Min(10, exponent)));
            }
            else if (activeCurveHandle == "classic-cap")
            {
                string capMode = SelectedCapMode(ClassicCapModeBox);
                double horizontalTravel = position.X - curveDragStart.X;
                double verticalTravel = position.Y - curveDragStart.Y;
                double capInput = Math.Max(0.01, Math.Min(40, curveDragStartValue + horizontalTravel / chartPlotWidth * 40.0));
                double responseHeight = Math.Max(80, chartPlotHeight / 2.0);
                double capOutput = Math.Max(0.01, curveDragStartSecondaryValue) * Math.Exp(-verticalTravel / responseHeight);
                capOutput = Math.Max(0.01, Math.Min(100, capOutput));
                if (!String.Equals(capMode, "output", StringComparison.OrdinalIgnoreCase)) ClassicCapInputBox.Text = FormatNumber(capInput);
                if (!String.Equals(capMode, "input", StringComparison.OrdinalIgnoreCase)) ClassicCapOutputBox.Text = FormatNumber(capOutput);
            }

            DriverStatus.Text = T("Pending — press Save & Apply");
            DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            int now = Environment.TickCount;
            if (unchecked((uint)(now - lastCurveDragRenderTick)) >= 24)
            {
                lastCurveDragRenderTick = now;
                DrawChart();
            }
        }

        private void ChartCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (String.IsNullOrEmpty(activeCurveHandle)) return;
            activeCurveHandle = null;
            activeLutPointIndex = -1;
            ChartCanvas.ReleaseMouseCapture();
            DrawChart();
            e.Handled = true;
        }

        private void ChartCanvas_LostMouseCapture(object sender, MouseEventArgs e)
        {
            activeCurveHandle = null;
            activeLutPointIndex = -1;
        }

        private void DrawChart()
        {
            if (!IsLoaded || ChartCanvas.ActualWidth < 200 || ChartCanvas.ActualHeight < 150 || settings == null) return;
            ChartCanvas.Children.Clear();
            chartXMax = GetChartInputMaximum();
            mouseMarker = null;
            mouseGuide = null;
            mouseMarkerLabel = null;
            List<double> values;
            try { values = CalculateCurve(chartXMax); }
            catch (Exception)
            {
                displayedCurve.Clear();
                StatOutput.Text = StatX.Text = StatY.Text = "—";
                AddLabel(T("Curve preview unavailable. Check the curve parameters."),
                    10, 30, ChartCanvas.ActualWidth - 20, TextAlignment.Center, "#DCE6F4");
                ApplyThemeToVisualTree(ChartCanvas);
                return;
            }
            displayedCurve = values;

            double width = ChartCanvas.ActualWidth;
            double height = ChartCanvas.ActualHeight;
            double left = 72, right = 24, top = 30, bottom = 58;
            double plotWidth = Math.Max(1, width - left - right);
            double plotHeight = Math.Max(1, height - top - bottom);
            double minValue = values.Min();
            double maxValue = values.Max();
            double yMin = Math.Max(0, Math.Floor(minValue * 100.0) / 100.0);
            double yMax = Math.Max(yMin + 1, Math.Ceiling(maxValue * 1.08 * 100.0) / 100.0);
            chartPlotLeft = left;
            chartPlotTop = top;
            chartPlotWidth = plotWidth;
            chartPlotHeight = plotHeight;
            chartYMin = yMin;
            chartYMax = yMax;

            for (int i = 0; i <= 8; i++)
            {
                double x = left + plotWidth * i / 8.0;
                AddLine(x, top, x, top + plotHeight, i % 2 == 0 ? "#253752" : "#1B2B42", i % 2 == 0 ? 1 : 0.7, i % 2 == 0 ? null : new DoubleCollection(new double[] { 2, 4 }));
                if (i % 2 == 0) AddLabel((chartXMax * i / 8.0).ToString("0.##", CultureInfo.InvariantCulture), x - 20, top + plotHeight + 9, 42, TextAlignment.Center, "#A8B4C7");
            }
            for (int i = 0; i <= 5; i++)
            {
                double y = top + plotHeight * i / 5.0;
                AddLine(left, y, left + plotWidth, y, "#263852", 1, new DoubleCollection(new double[] { 2, 4 }));
                double labelValue = yMax - (yMax - yMin) * i / 5.0;
                AddLabel(labelValue.ToString("0.##", CultureInfo.InvariantCulture), 4, y - 10, 58, TextAlignment.Right, "#A8B4C7");
            }

            PointCollection curve = new PointCollection();
            PointCollection area = new PointCollection();
            area.Add(new Point(left, top + plotHeight));
            for (int i = 0; i < values.Count; i++)
            {
                double x = left + plotWidth * i / (values.Count - 1.0);
                double y = top + plotHeight - (values[i] - yMin) / (yMax - yMin) * plotHeight;
                Point point = new Point(x, y);
                curve.Add(point);
                area.Add(point);
            }
            area.Add(new Point(left + plotWidth, top + plotHeight));
            Polygon fill = new Polygon();
            fill.Points = area;
            fill.Fill = new LinearGradientBrush(Color.FromArgb(90, 21, 148, 251), Color.FromArgb(5, 21, 148, 251), new Point(0, 0), new Point(0, 1));
            ChartCanvas.Children.Add(fill);
            Polyline line = new Polyline();
            line.Points = curve;
            line.Stroke = new SolidColorBrush(Color.FromRgb(21, 148, 251));
            line.StrokeThickness = 3;
            ChartCanvas.Children.Add(line);
            if (String.Equals(SelectedMode(), "natural", StringComparison.OrdinalIgnoreCase)) AddNaturalCurveHandles(values);
            else if (String.Equals(SelectedMode(), "classic", StringComparison.OrdinalIgnoreCase)) AddClassicCurveHandles(values);
            else if (String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase)) AddLutCurveHandles();
            PositionMouseMarker();

            AddLabel(T("Input Speed (counts/ms)"), left + plotWidth / 2 - 100, height - 32, 200, TextAlignment.Center, "#DCE6F4");
            TextBlock vertical = new TextBlock();
            vertical.Text = T("Ratio of Output to Input");
            vertical.Foreground = new SolidColorBrush(Color.FromRgb(220, 230, 244));
            vertical.RenderTransform = new RotateTransform(-90);
            Canvas.SetLeft(vertical, 14);
            Canvas.SetTop(vertical, top + plotHeight / 2 + 80);
            ChartCanvas.Children.Add(vertical);

            int atTen = Math.Min(values.Count - 1, (int)Math.Round((values.Count - 1) * Math.Min(10.0, chartXMax) / chartXMax));
            StatOutput.Text = values[atTen].ToString("0.00", CultureInfo.InvariantCulture);
            StatX.Text = (10 * values[atTen]).ToString("0.0", CultureInfo.InvariantCulture);
            StatY.Text = (10 * values[atTen] * ParseOrDefault(RatioBox.Text, 1)).ToString("0.0", CultureInfo.InvariantCulture);
            ApplyThemeToVisualTree(ChartCanvas);
        }

        private void AddNaturalCurveHandles(List<double> values)
        {
            if (values == null || values.Count < 2 || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            double offset = Math.Max(0, Math.Min(40, ParseOrDefault(OffsetBox.Text, 0)));
            double decay = Math.Max(0.01, Math.Min(20, ParseOrDefault(DecayBox.Text, 1)));
            double riseInput = Math.Max(offset + 1, Math.Min(39, offset + 10.0 / decay));
            AddNaturalCurveHandle("offset", "Curve Start", offset, CurveValueAtInput(values, offset), "#FFBC52");
            AddNaturalCurveHandle("decay", "Curve Rise", riseInput, CurveValueAtInput(values, riseInput), "#42D6FF");
            AddNaturalCurveHandle("limit", "Curve Limit", 40, CurveValueAtInput(values, 40), "#D87CFF");
        }

        private void AddClassicCurveHandles(List<double> values)
        {
            if (values == null || values.Count < 2 || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            double offset = Math.Max(0, Math.Min(40, ParseOrDefault(ClassicOffsetBox.Text, 0)));
            double remaining = Math.Max(1, 40 - offset);
            double rateInput = Math.Min(39, offset + Math.Max(2, remaining * 0.28));
            double exponentInput = Math.Min(39.5, offset + Math.Max(5, remaining * 0.62));
            double capInput = Math.Max(0.01, Math.Min(40, ParseOrDefault(ClassicCapInputBox.Text, 15)));
            string capMode = SelectedCapMode(ClassicCapModeBox);
            if (String.Equals(capMode, "output", StringComparison.OrdinalIgnoreCase))
            {
                double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
                double target = Math.Max(0.01, ParseOrDefault(ClassicCapOutputBox.Text, 1.5)) * sensitivity;
                capInput = 40;
                for (int index = 0; index < values.Count; index++)
                {
                    if (values[index] >= target)
                    {
                        capInput = 40.0 * index / (values.Count - 1.0);
                        break;
                    }
                }
            }

            AddClassicCurveHandle("classic-offset", "Classic Start", offset, CurveValueAtInput(values, offset), ClassicOffsetBox.Text, "#FFBC52", Cursors.SizeWE);
            AddClassicCurveHandle("classic-rate", "Classic Rate", rateInput, CurveValueAtInput(values, rateInput), ClassicAccelerationBox.Text, "#42D6FF", Cursors.SizeNS);
            AddClassicCurveHandle("classic-exponent", "Classic Shape", exponentInput, CurveValueAtInput(values, exponentInput), ClassicExponentBox.Text, "#A98BFF", Cursors.SizeNS);
            AddClassicCurveHandle("classic-cap", "Classic Cap", capInput, CurveValueAtInput(values, capInput), ClassicCapInputBox.Text + " / " + ClassicCapOutputBox.Text, "#FF62C0", Cursors.SizeAll);
        }

        private void AddClassicCurveHandle(string name, string title, double input, double ratio, string value, string color, Cursor cursor)
        {
            double x = chartPlotLeft + Math.Max(0, Math.Min(40, input)) / 40.0 * chartPlotWidth;
            double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
            y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));
            Ellipse handle = new Ellipse
            {
                Width = 17,
                Height = 17,
                Fill = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                Stroke = Brushes.White,
                StrokeThickness = 2,
                Cursor = cursor,
                Tag = name,
                ToolTip = T(title) + ": " + value
            };
            handle.MouseLeftButtonDown += CurveDragHandle_MouseLeftButtonDown;
            Panel.SetZIndex(handle, 40);
            Canvas.SetLeft(handle, x - handle.Width / 2);
            Canvas.SetTop(handle, y - handle.Height / 2);
            ChartCanvas.Children.Add(handle);

            TextBlock label = new TextBlock
            {
                Text = T(title),
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                IsHitTestVisible = false
            };
            label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double labelLeft = name == "classic-cap" ? x - label.DesiredSize.Width - 12 : x + 11;
            Canvas.SetLeft(label, Math.Max(chartPlotLeft, Math.Min(chartPlotLeft + chartPlotWidth - label.DesiredSize.Width, labelLeft)));
            Canvas.SetTop(label, Math.Max(chartPlotTop, y - 24));
            Panel.SetZIndex(label, 39);
            ChartCanvas.Children.Add(label);
        }

        private void AddLutCurveHandles()
        {
            if (lutWorkingPoints.Count < 2 || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
            for (int i = 1; i < lutWorkingPoints.Count; i++)
            {
                Point point = lutWorkingPoints[i];
                if (point.X <= 0 || point.X > chartXMax) continue;
                double ratio = point.Y / point.X * sensitivity;
                double x = chartPlotLeft + point.X / chartXMax * chartPlotWidth;
                double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
                y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));
                bool selected = i == selectedLutPointIndex;
                bool finalPoint = i == lutWorkingPoints.Count - 1;
                Ellipse handle = new Ellipse
                {
                    Width = selected ? 19 : finalPoint ? 17 : 15,
                    Height = selected ? 19 : finalPoint ? 17 : 15,
                    Fill = new SolidColorBrush(selected || finalPoint ? Color.FromRgb(216, 124, 255) : Color.FromRgb(66, 214, 255)),
                    Stroke = Brushes.White,
                    StrokeThickness = 2,
                    Cursor = Cursors.SizeAll,
                    Tag = "lut:" + i.ToString(CultureInfo.InvariantCulture),
                    ToolTip = point.X.ToString("0.##", CultureInfo.InvariantCulture) + " → " + point.Y.ToString("0.##", CultureInfo.InvariantCulture)
                };
                handle.MouseLeftButtonDown += CurveDragHandle_MouseLeftButtonDown;
                Panel.SetZIndex(handle, 42);
                Canvas.SetLeft(handle, x - handle.Width / 2);
                Canvas.SetTop(handle, y - handle.Height / 2);
                ChartCanvas.Children.Add(handle);
                if (selected || finalPoint)
                {
                    TextBlock label = new TextBlock
                    {
                        Text = selected
                            ? point.X.ToString("0.##", CultureInfo.InvariantCulture) + ", " + point.Y.ToString("0.##", CultureInfo.InvariantCulture)
                            : T("Final Level"),
                        Foreground = new SolidColorBrush(Color.FromRgb(216, 124, 255)),
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        IsHitTestVisible = false
                    };
                    label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
                    Canvas.SetLeft(label, Math.Max(chartPlotLeft, Math.Min(chartPlotLeft + chartPlotWidth - label.DesiredSize.Width, x + 12)));
                    Canvas.SetTop(label, Math.Max(chartPlotTop, y - 25));
                    Panel.SetZIndex(label, 41);
                    ChartCanvas.Children.Add(label);
                }
            }
        }

        private double CurveValueAtInput(List<double> values, double input)
        {
            return CurveMath.CurveRatioAt(values, chartXMax, input);
        }

        private void AddNaturalCurveHandle(string name, string title, double input, double ratio, string color)
        {
            double x = chartPlotLeft + input / 40.0 * chartPlotWidth;
            double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
            y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));
            Ellipse handle = new Ellipse
            {
                Width = 17,
                Height = 17,
                Fill = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                Stroke = Brushes.White,
                StrokeThickness = 2,
                Cursor = Cursors.Hand,
                Tag = name,
                ToolTip = T(title) + ": " + (name == "offset" ? OffsetBox.Text : name == "decay" ? DecayBox.Text : LimitBox.Text)
            };
            handle.MouseLeftButtonDown += CurveDragHandle_MouseLeftButtonDown;
            Panel.SetZIndex(handle, 40);
            Canvas.SetLeft(handle, x - handle.Width / 2);
            Canvas.SetTop(handle, y - handle.Height / 2);
            ChartCanvas.Children.Add(handle);

            TextBlock label = new TextBlock
            {
                Text = T(title),
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                IsHitTestVisible = false
            };
            label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double labelLeft = name == "limit" ? x - label.DesiredSize.Width - 12 : x + 11;
            Canvas.SetLeft(label, Math.Max(chartPlotLeft, Math.Min(chartPlotLeft + chartPlotWidth - label.DesiredSize.Width, labelLeft)));
            Canvas.SetTop(label, Math.Max(chartPlotTop, y - 24));
            Panel.SetZIndex(label, 39);
            ChartCanvas.Children.Add(label);
        }

        private void PositionMouseMarker()
        {
            if (!hasMouseMarker || displayedCurve.Count < 2 || chartPlotWidth <= 0 || chartYMax <= chartYMin) return;
            double shownInput = Math.Max(0, Math.Min(chartXMax, lastMarkerInputSpeed));
            double shownRatio = CurveRatioAt(shownInput);
            double x = chartPlotLeft + shownInput / chartXMax * chartPlotWidth;
            double y = chartPlotTop + chartPlotHeight - (shownRatio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
            y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));

            if (mouseGuide == null)
            {
                mouseGuide = new Line();
                mouseGuide.Stroke = new SolidColorBrush(Color.FromArgb(150, 255, 59, 78));
                mouseGuide.StrokeThickness = 1;
                mouseGuide.StrokeDashArray = new DoubleCollection(new double[] { 3, 4 });
                Panel.SetZIndex(mouseGuide, 20);
                ChartCanvas.Children.Add(mouseGuide);
            }
            mouseGuide.X1 = x;
            mouseGuide.X2 = x;
            mouseGuide.Y1 = y;
            mouseGuide.Y2 = chartPlotTop + chartPlotHeight;

            if (mouseMarker == null)
            {
                mouseMarker = new Ellipse();
                mouseMarker.Width = 13;
                mouseMarker.Height = 13;
                mouseMarker.Fill = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                mouseMarker.Stroke = new SolidColorBrush(Color.FromRgb(255, 190, 198));
                mouseMarker.StrokeThickness = 2;
                Panel.SetZIndex(mouseMarker, 22);
                ChartCanvas.Children.Add(mouseMarker);
            }
            Canvas.SetLeft(mouseMarker, x - mouseMarker.Width / 2);
            Canvas.SetTop(mouseMarker, y - mouseMarker.Height / 2);

            if (mouseMarkerLabel == null)
            {
                TextBlock labelText = new TextBlock();
                labelText.Foreground = Brushes.White;
                labelText.FontSize = 12;
                labelText.Padding = new Thickness(7, 3, 7, 3);
                mouseMarkerLabel = new Border();
                mouseMarkerLabel.Background = new SolidColorBrush(Color.FromArgb(235, 33, 17, 29));
                mouseMarkerLabel.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                mouseMarkerLabel.BorderThickness = new Thickness(1);
                mouseMarkerLabel.CornerRadius = new CornerRadius(5);
                mouseMarkerLabel.Child = labelText;
                Panel.SetZIndex(mouseMarkerLabel, 23);
                ChartCanvas.Children.Add(mouseMarkerLabel);
            }
            TextBlock markerText = (TextBlock)mouseMarkerLabel.Child;
            markerText.Text = shownInput.ToString("0.0", CultureInfo.InvariantCulture) + " counts/ms  •  " + shownRatio.ToString("0.00", CultureInfo.InvariantCulture) + "×";
            mouseMarkerLabel.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double labelWidth = mouseMarkerLabel.DesiredSize.Width;
            double labelLeft = x + 11;
            if (labelLeft + labelWidth > chartPlotLeft + chartPlotWidth) labelLeft = x - labelWidth - 11;
            Canvas.SetLeft(mouseMarkerLabel, Math.Max(chartPlotLeft, labelLeft));
            Canvas.SetTop(mouseMarkerLabel, Math.Max(chartPlotTop, y - 38));
        }

        private List<double> CalculateCurve(double maximumInputSpeed)
        {
            try
            {
                JObject edited = CreateEditedSettings();
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                return SampleEditedCurve(edited, index, maximumInputSpeed);
            }
            catch
            {
                if (additionalCurveEditors.ContainsKey(SelectedMode())) throw;
                double sens = ParseOrDefault(SensBox.Text, 1);
                double offset = ParseOrDefault(OffsetBox.Text, 0);
                double decay = ParseOrDefault(DecayBox.Text, 1);
                double limit = ParseOrDefault(LimitBox.Text, 1);
                return CurveMath.SampleNaturalFallback(maximumInputSpeed, sens, offset, decay, limit);
            }
        }

        private List<double> SampleEditedCurve(JObject edited, int index, double maximumInputSpeed)
        {
            try
            {
                return DriverClient.SampleCurve(edited, index, maximumInputSpeed,
                    T("The configuration was rejected by the original Raw Accel engine."));
            }
            catch (ArithmeticException ex)
            {
                throw new InvalidDataException(T("Curve preview unavailable. Check the curve parameters."), ex);
            }
        }

        private static double ParseOrDefault(string text, double fallback)
        {
            return CurveMath.ParseNumber(text, fallback);
        }

        private void AddLine(double x1, double y1, double x2, double y2, string color, double thickness, DoubleCollection dash)
        {
            Line line = new Line();
            line.X1 = x1; line.Y1 = y1; line.X2 = x2; line.Y2 = y2;
            line.Stroke = (SolidColorBrush)new BrushConverter().ConvertFrom(color);
            line.StrokeThickness = thickness;
            line.StrokeDashArray = dash;
            ChartCanvas.Children.Add(line);
        }

        private void AddLabel(string text, double left, double top, double width, TextAlignment alignment, string color)
        {
            TextBlock label = new TextBlock();
            label.Text = text;
            label.Width = width;
            label.TextAlignment = alignment;
            label.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(color);
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            ChartCanvas.Children.Add(label);
        }

        private void Themes_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Collapsed;
            AdvancedPage.Visibility = Visibility.Collapsed;
            ThemesPage.Visibility = Visibility.Visible;
            HelpPage.Visibility = Visibility.Collapsed;
            UpdateNavigationAppearance();
            UpdateThemeSelection();
        }

        private void Help_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Collapsed;
            AdvancedPage.Visibility = Visibility.Collapsed;
            ThemesPage.Visibility = Visibility.Collapsed;
            HelpPage.Visibility = Visibility.Visible;
            UpdateHelpStatus();
            UpdateNavigationAppearance();
        }

        private void HelpGoCharts_Click(object sender, RoutedEventArgs e)
        {
            Charts_Click(sender, e);
        }

        private void HelpGoAdvanced_Click(object sender, RoutedEventArgs e)
        {
            Advanced_Click(sender, e);
        }

        private void OpenGuide_Click(object sender, RoutedEventArgs e)
        {
            ShowHelpDocument(T("Complete Guide"), BuildGuideContent());
        }

        private void OpenFaq_Click(object sender, RoutedEventArgs e)
        {
            ShowHelpDocument(T("Frequently Asked Questions"), BuildFaqContent());
        }

        private async void GenerateDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            GenerateDiagnosticsButton.IsEnabled = false;
            DiagnosticsSnapshot snapshot = new DiagnosticsSnapshot
            {
                ApplicationVersion = UpdateService.CurrentVersionText,
                ConfigurationStatus = DriverStatus.Text,
                PollingRate = measuredPollingRate
            };
            string language = currentLanguage;
            try
            {
                string report = await Task.Run(() =>
                {
                    driverClient.ReadDiagnostics(snapshot);
                    return DiagnosticsService.CreateReport(snapshot, CrashReporter.CrashLogPath,
                        text => Localization.TranslateDiagnostic(text, language));
                });
                ShowHelpDocument(DiagnosticText("Driver and system diagnostics"), report, true);
            }
            catch (Exception)
            {
                MessageBox.Show(this, DiagnosticText("Could not generate the diagnostic report."), DiagnosticText("Driver and system diagnostics"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                GenerateDiagnosticsButton.IsEnabled = true;
            }
        }

        private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(HelpDocumentContent.Text);
                HelpDocumentFooter.Text = DiagnosticText("Diagnostic report copied.");
            }
            catch (ExternalException)
            {
                MessageBox.Show(this, DiagnosticText("Could not copy the diagnostic report."), DiagnosticText("Driver and system diagnostics"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SaveDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = DiagnosticText("Save diagnostic report"),
                Filter = DiagnosticText("Text files (*.txt)") + "|*.txt",
                FileName = "RawAccelReimagined-diagnostics.txt",
                DefaultExt = ".txt",
                AddExtension = true,
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, HelpDocumentContent.Text);
                HelpDocumentFooter.Text = DiagnosticText("Diagnostic report saved.");
            }
            catch (Exception)
            {
                MessageBox.Show(this, DiagnosticText("Could not save the diagnostic report."), DiagnosticText("Driver and system diagnostics"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private string DiagnosticText(string english)
        {
            return Localization.TranslateDiagnostic(english, currentLanguage);
        }

        private void ShowHelpDocument(string title, string content, bool diagnostics = false)
        {
            HelpDocumentTitle.Text = title;
            HelpDocumentSubtitle.Text = diagnostics
                ? "Raw Accel Reimagined " + UpdateService.CurrentVersionText
                : T("Built-in documentation") + " • Raw Accel Reimagined " + UpdateService.CurrentVersionText;
            HelpDocumentLanguage.Text = currentLanguage == "pt-BR" ? "Português" : "English";
            HelpDocumentContent.Text = content;
            HelpDocumentFooter.Text = diagnostics ? DiagnosticText("Review the report before sharing it.")
                : T("This viewer keeps the documentation inside the application.");
            CopyDiagnosticsButton.Visibility = diagnostics ? Visibility.Visible : Visibility.Collapsed;
            SaveDiagnosticsButton.Visibility = diagnostics ? Visibility.Visible : Visibility.Collapsed;
            CloseHelpDocumentButton.Content = diagnostics ? DiagnosticText("Close report") : T("Close Guide");
            HelpDocumentOverlay.Visibility = Visibility.Visible;
            HelpDocumentScroll.ScrollToTop();
            CloseHelpDocumentButton.Focus();
        }

        private void CloseHelpDocument_Click(object sender, RoutedEventArgs e)
        {
            HelpDocumentOverlay.Visibility = Visibility.Collapsed;
        }

        private string BuildGuideContent()
        {
            if (currentLanguage == "pt-BR")
            {
                return String.Join(Environment.NewLine, new[]
                {
                    "GUIA COMPLETO",
                    "",
                    "1. ANTES DE COMEÇAR",
                    "O Raw Accel Reimagined controla a interface, os perfis e a comunicação com o driver Raw Accel. Faça alterações graduais e mantenha uma cópia dos perfis importantes.",
                    "",
                    "2. PERFIS E DISPOSITIVOS",
                    "• Escolha o perfil ativo no seletor superior.",
                    "• Em Avançado, você pode criar, duplicar, renomear, importar ou exportar perfis.",
                    "• Um mouse associado utiliza somente o perfil atribuído a ele. Alterar outro perfil não modificará esse mouse.",
                    "• Teclados que expõem uma interface compatível com mouse podem aparecer na detecção. Marque-os como Não é um mouse para ocultá-los.",
                    "",
                    "3. CONTROLES PRINCIPAIS",
                    "Multiplicador de sensibilidade: altera a sensibilidade base em todas as velocidades. 1,00 mantém o valor original.",
                    "Proporção Y / X: altera a sensibilidade vertical em relação à horizontal. 1,05 deixa o eixo vertical aproximadamente 5% mais rápido.",
                    "Rotação: gira os eixos usados nos cálculos direcionais. Normalmente deve permanecer em 0.",
                    "Resposta vertical: Ativação vertical muda quando o eixo vertical entra na curva; Intensidade vertical aumenta somente a parte acelerada do movimento vertical.",
                    "",
                    "4. ESCOLHENDO UMA CURVA",
                    "Natural: crescimento suave e progressivo. É a opção mais simples para começar.",
                    "Clássica: oferece controle matemático de taxa, expoente, deslocamento e limite.",
                    "Salto: cria uma mudança mais direta entre duas regiões de sensibilidade.",
                    "Síncrona: organiza a mudança de sensibilidade ao redor de uma velocidade central.",
                    "Potência: aumenta a aceleração seguindo uma curva exponencial.",
                    "LUT: permite edição livre ponto a ponto, sem ficar presa a uma fórmula específica.",
                    "Sem aceleração: mantém apenas a sensibilidade base e os ajustes direcionais.",
                    "",
                    "5. GRÁFICO E EDITOR LUT",
                    "O eixo horizontal representa a velocidade física de entrada em counts/ms. O eixo vertical representa a proporção entre saída e entrada. Um valor 2,00 significa aproximadamente o dobro da saída naquela velocidade.",
                    "O marcador ao vivo mostra a região da curva alcançada pelo movimento atual. Valores muito altos fora da velocidade que você realmente atinge não serão percebidos.",
                    "No modo LUT, arraste os pontos, adicione novos pontos ou remova o ponto selecionado. O último ponto determina onde a curva termina.",
                    "A escala horizontal do editor se expande automaticamente para mostrar todos os pontos LUT, inclusive acima de 40 counts/ms. Para copiar uma curva exata, cole os pontos no campo no formato x,y;x,y e clique em Usar pontos digitados. Exemplo: 10.0,0.5;26.0,0.5;26.01,0.75;60.0,1.0;72.0,1.01.",
                    "",
                    "6. AJUSTES AVANÇADOS",
                    "Dispositivo e entrada: configure DPI e polling rate somente quando necessário. O valor 0 mantém a detecção automática onde ela estiver disponível.",
                    "Suavização e estabilidade: valores maiores podem estabilizar leituras, mas a suavização de saída adiciona latência. Para jogos competitivos, comece em 0.",
                    "Ajustes de eixos: permitem diferenças entre esquerda/direita e cima/baixo. Angle Snapping corrige movimentos próximos dos eixos e deve ser usado com cuidado.",
                    "Driver e recuperação: teste a conexão, reaplique a configuração já salva ou desative a aceleração.",
                    "",
                    "7. SALVAR, APLICAR E RESTAURAR",
                    "As alterações da página Gráficos só chegam ao driver depois de Salvar e aplicar. Restaurar padrões mostra uma prévia segura; o driver não é alterado até você confirmar com Salvar e aplicar.",
                    "",
                    "8. BANDEJA E ENCERRAMENTO",
                    "O botão X oculta o aplicativo na área de notificação e mantém a aceleração ativa. Para encerrar e desativar a aceleração, clique com o botão direito no ícone da bandeja e escolha Fechar (desativar aceleração).",
                    "",
                    "9. ATUALIZAÇÕES",
                    "A verificação automática pode ser controlada em Temas. Depois de uma atualização concluída, o aplicativo mostra as novidades e preserva perfis, configurações, idioma, tema e associações de dispositivos.",
                    "",
                    "10. MÉTODO RECOMENDADO DE TESTE",
                    "1) Exporte o perfil atual.  2) Altere um parâmetro.  3) Salve e aplique.  4) Teste movimentos lentos e rápidos.  5) Observe o marcador do gráfico antes de continuar."
                });
            }

            return String.Join(Environment.NewLine, new[]
            {
                "COMPLETE GUIDE",
                "",
                "1. BEFORE YOU START",
                "Raw Accel Reimagined manages the interface, profiles and communication with the Raw Accel driver. Make gradual changes and keep a copy of important profiles.",
                "",
                "2. PROFILES AND DEVICES",
                "• Choose the active profile from the selector at the top.",
                "• In Advanced, you can create, duplicate, rename, import or export profiles.",
                "• An associated mouse only uses its assigned profile. Editing another profile will not change that mouse.",
                "• Keyboards that expose a mouse-capable interface may appear during detection. Mark them as Not a Mouse to hide them.",
                "",
                "3. MAIN CONTROLS",
                "Sens Multiplier: changes base sensitivity at every speed. 1.00 preserves the original value.",
                "Y / X Ratio: changes vertical sensitivity relative to horizontal sensitivity. 1.05 makes vertical output approximately 5% faster.",
                "Rotation: rotates the axes used by directional calculations. It should normally remain at 0.",
                "Vertical Response: Vertical Activation changes when vertical movement enters the curve; Vertical Accel Strength increases only the accelerated part of vertical movement.",
                "",
                "4. CHOOSING A CURVE",
                "Natural: smooth and progressive growth. It is the simplest starting point.",
                "Classic: mathematical control over rate, exponent, offset and cap.",
                "Jump: creates a more direct transition between two sensitivity regions.",
                "Synchronous: arranges sensitivity changes around a central speed.",
                "Power: increases acceleration using an exponential curve.",
                "LUT: free point-by-point editing without being restricted to one formula.",
                "No Accel: keeps only base sensitivity and directional adjustments.",
                "",
                "5. GRAPH AND LUT EDITOR",
                "The horizontal axis represents physical input speed in counts/ms. The vertical axis is the output-to-input ratio. A value of 2.00 means approximately twice the output at that speed.",
                "The live marker shows the part of the curve reached by current movement. Very high values outside the speed you actually reach will not be felt.",
                "In LUT mode, drag points, add points or remove the selected point. The final point controls where the curve ends.",
                "The editor's horizontal scale expands automatically to show every LUT point, including points above 40 counts/ms. To copy an exact curve, paste points in the x,y;x,y field and select Use Typed Points. Example: 10.0,0.5;26.0,0.5;26.01,0.75;60.0,1.0;72.0,1.01.",
                "",
                "6. ADVANCED SETTINGS",
                "Device & Input: configure DPI and polling rate only when needed. A value of 0 keeps automatic detection where available.",
                "Smoothing & Stability: higher values may stabilize readings, but output smoothing adds latency. For competitive games, start at 0.",
                "Axis Tuning: allows differences between left/right and up/down. Angle Snapping corrects movement near the axes and should be used carefully.",
                "Driver & Recovery: test the connection, reapply the saved configuration or disable acceleration.",
                "",
                "7. SAVE, APPLY AND RESTORE",
                "Changes on Charts only reach the driver after Save & Apply. Restore Defaults provides a safe preview; the driver is not changed until you confirm with Save & Apply.",
                "",
                "8. TRAY AND EXIT",
                "The X button hides the application in the notification area and keeps acceleration active. To exit and disable acceleration, right-click the tray icon and choose Close (disable acceleration).",
                "",
                "9. UPDATES",
                "Automatic update checks can be controlled under Themes. After a successful update, the application shows what changed and preserves profiles, settings, language, theme and device associations.",
                "",
                "10. RECOMMENDED TEST METHOD",
                "1) Export the current profile.  2) Change one parameter.  3) Save & Apply.  4) Test slow and fast movements.  5) Watch the graph marker before continuing."
            });
        }

        private string BuildFaqContent()
        {
            if (currentLanguage == "pt-BR")
            {
                return String.Join(Environment.NewLine, new[]
                {
                    "PERGUNTAS FREQUENTES",
                    "",
                    "Minha alteração não afetou o mouse.",
                    "Confirme se clicou em Salvar e aplicar e se o mouse está associado ao perfil selecionado.",
                    "",
                    "Por que um valor LUT alto não deixa o mouse rápido?",
                    "O ponto pode estar fora da velocidade que você realmente alcança, ou outro perfil pode controlar o mouse. Observe o marcador ao vivo.",
                    "",
                    "Posso usar valores decimais?",
                    "Sim. Os campos aceitam ponto ou vírgula, por exemplo 1.05 ou 1,05.",
                    "",
                    "Fechar a janela desativa a aceleração?",
                    "Não. O X envia o aplicativo para a bandeja. Use Fechar (desativar aceleração) no menu do ícone da bandeja.",
                    "",
                    "Por que um teclado aparece nos dispositivos?",
                    "Alguns teclados expõem uma interface HID compatível com mouse. Use Não é um mouse para ocultá-lo localmente.",
                    "",
                    "Restaurar padrões altera o driver imediatamente?",
                    "Não. Ele cria uma prévia. A alteração só chega ao driver depois de Salvar e aplicar.",
                    "",
                    "A atualização apaga meus perfis?",
                    "Não. O atualizador preserva perfis, configurações, tema, idioma e associações de dispositivos.",
                    "",
                    "Onde devo ajustar diferenças entre cima e baixo?",
                    "Use Proporção cima/baixo em Ajustes de eixos. Resposta vertical altera a entrada na curva e a força acelerada do eixo vertical como um todo."
                });
            }

            return String.Join(Environment.NewLine, new[]
            {
                "FREQUENTLY ASKED QUESTIONS",
                "",
                "My change did not affect the mouse.",
                "Confirm that you pressed Save & Apply and that the mouse is associated with the selected profile.",
                "",
                "Why does a high LUT value not make the mouse fast?",
                "The point may be outside the speed you actually reach, or another profile may control the mouse. Watch the live marker.",
                "",
                "Can I use decimal values?",
                "Yes. Fields accept a period or comma, for example 1.05 or 1,05.",
                "",
                "Does closing the window disable acceleration?",
                "No. The X button sends the application to the tray. Use Close (disable acceleration) from the tray icon menu.",
                "",
                "Why does a keyboard appear under devices?",
                "Some keyboards expose a mouse-capable HID interface. Use Not a Mouse to hide it locally.",
                "",
                "Does Restore Defaults change the driver immediately?",
                "No. It creates a preview. The change only reaches the driver after Save & Apply.",
                "",
                "Does an update delete my profiles?",
                "No. The updater preserves profiles, settings, theme, language and device associations.",
                "",
                "Where should I adjust differences between up and down?",
                "Use Up / Down Ratio under Axis Tuning. Vertical Response changes curve entry and accelerated strength for the vertical axis as a whole."
            });
        }

        private void OpenProject_Click(object sender, RoutedEventArgs e)
        {
            OpenHelpResource("https://github.com/diskcell/Raw-Accel-Reimagined");
        }

        private void OpenReleases_Click(object sender, RoutedEventArgs e)
        {
            OpenHelpResource("https://github.com/diskcell/Raw-Accel-Reimagined/releases");
        }

        private void OpenHelpResource(string target)
        {
            try
            {
                bool webTarget = Uri.IsWellFormedUriString(target, UriKind.Absolute);
                if (!webTarget && !File.Exists(target))
                    throw new FileNotFoundException(T("The requested help resource could not be found."), target);
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                string message = ex is FileNotFoundException
                    ? T("The requested help resource could not be found.")
                    : ex.Message;
                MessageBox.Show(this, message, T("Unable to open help"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) Maximize_Click(sender, e);
            else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) { HideToTray(); }
        private void Maximize_Click(object sender, RoutedEventArgs e) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }
        private void Close_Click(object sender, RoutedEventArgs e) { HideToTray(); }
    }
}
