using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Enumeration;
using Windows.Devices.Sensors.Custom;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Auto Backlight")]
[assembly: AssemblyVersion("1.3.1")]

/// Keyboard backlight through Lenovo's power driver. Levels: 0 off, 1 low, 2 high.
static class Backlight
{
    const uint GetCode = 2238080, SetCode = 2238084;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref int input, int inputSize, out int output, int outputSize, out int returned, IntPtr overlapped);

    static int Call(uint code, int input)
    {
        using (var device = CreateFile(@"\\.\IBMPmDrv", 0x80000000, 1, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            int output, returned;
            if (device.IsInvalid || !DeviceIoControl(device, code, ref input, 4, out output, 4, out returned, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return output;
        }
    }

    static int ReadState()
    {
        int state = Call(GetCode, 0);
        if ((state & 0x50000) != 0x50000) throw new Win32Exception("The keyboard light is not ready.");
        return state;
    }

    // The driver wants its own flags handed back along with the new level.
    public static int SetArgument(int state, int level)
    {
        return ((state & 0x200000) != 0 ? 0x100 : 0) | (state & 0xF0) | level;
    }

    public static int Level
    {
        get { return ReadState() & 0xF; }
        set { if (Call(SetCode, SetArgument(ReadState(), value)) != 0) throw new Win32Exception("The driver refused the new level."); }
    }
}

/// The presence-detection chip next to the camera. Reads 1 in a bright room, 2 in a dark one.
class RoomSensor
{
    static readonly Guid Kind = new Guid("000000e1-766d-4333-8262-27e82dd158b1");
    const string LevelKey = "{C458F8A7-4AE8-4777-9607-2E9BDD65110A} 161";
    CustomSensor sensor;
    public event Action<int> Read;

    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> operation)
    {
        for (int i = 0; operation.Status == Windows.Foundation.AsyncStatus.Started && i < 300; i++) Thread.Sleep(10);
        return operation.GetResults();
    }

    /// Switches the sensor on; it is switched off again after one reading. False if this laptop has no such sensor.
    public bool Request()
    {
        if (sensor == null)
        {
            var device = Wait(DeviceInformation.FindAllAsync(CustomSensor.GetDeviceSelector(Kind))).FirstOrDefault(d => d.Name.Contains("Brightness"));
            if (device == null) return false;
            sensor = Wait(CustomSensor.FromIdAsync(device.Id));
            if (sensor == null) return false;
        }
        sensor.ReadingChanged += OnReading;
        sensor.ReportInterval = Math.Max(sensor.MinimumReportInterval, 100u);
        return true;
    }

    void OnReading(CustomSensor source, CustomSensorReadingChangedEventArgs e)
    {
        object level;
        if (e.Reading.Properties.TryGetValue(LevelKey, out level)) Read(Convert.ToInt32(level));
    }

    public void Release()
    {
        if (sensor == null) return;
        sensor.ReadingChanged -= OnReading;
        sensor.ReportInterval = 0;
    }

    /// Forget the sensor so the next request looks it up again, for example after sleep.
    public void Reset()
    {
        try { Release(); } catch (Exception) { }
        sensor = null;
    }
}

class App
{
    const string Settings = @"HKEY_CURRENT_USER\Software\AutoBacklight";
    const string RunKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
    const int Bright = 1, Dark = 2;
    static readonly string[] LightNames = { "off", "low", "high" };
    static readonly string[] TimeFormats = { "H:mm", "H.mm", "HHmm", "%H", "h:mmtt", "htt" };

    readonly Window window;
    readonly TextBlock room, sensorText, status, timeError;
    readonly TextBox onBox, offBox;
    readonly List<TextBlock> letters = new List<TextBlock>();
    readonly Forms.NotifyIcon tray;
    readonly DispatcherTimer timer = new DispatcherTimer();
    readonly RoomSensor sensor = new RoomSensor();
    int darkLight;          // 1 low, 2 high
    bool byTime;            // follow the set times instead of the room sensor
    TimeSpan onAt, offAt;
    int level;              // last sensor reading, 0 before the first. With set times: dark while the light should be on
    int drawn = -2;         // light level the keys were last drawn with
    int settled;            // last reading that held long enough to act on
    bool waiting, quitting;
    DateTime asked, lastRead, changed, quickUntil;
    string sensorProblem, lightProblem;

    /// The light for a sensor reading, or -1 to leave it alone.
    static int LightFor(int level, int darkLight)
    {
        return level == Bright ? 0 : level == Dark ? darkLight : -1;
    }

    /// Whether a change has held long enough to act on. The sensor can flicker for a second or two.
    static bool Lasted(int level, int settled, TimeSpan held)
    {
        return level != settled && held >= TimeSpan.FromSeconds(3);
    }

    /// Whether the light should be on. The hours may run past midnight.
    static bool InHours(TimeSpan now, TimeSpan on, TimeSpan off)
    {
        return on < off ? now >= on && now < off : now >= on || now < off;
    }

    /// Accepts 17:00, 17.00, 1700, 17, 5pm and 5:30 pm.
    static bool ParseTime(string text, out TimeSpan time)
    {
        DateTime parsed;
        bool valid = DateTime.TryParseExact(text.Replace(" ", ""), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
        time = parsed.TimeOfDay;
        return valid;
    }

    static string TimeText(TimeSpan time) { return time.ToString(@"hh\:mm"); }

    static bool ParsesAs(string text, string expected) { TimeSpan time; return ParseTime(text, out time) ? TimeText(time) == expected : expected == null; }

    static bool SelfCheck()
    {
        TimeSpan five = TimeSpan.FromHours(17), eight = TimeSpan.FromHours(8), noon = TimeSpan.FromHours(12);
        return InHours(five, five, eight) && InHours(TimeSpan.Zero, five, eight) && !InHours(eight, five, eight) && !InHours(noon, five, eight)
            && InHours(noon, eight, five) && !InHours(five, eight, five) && !InHours(TimeSpan.Zero, eight, five)
            && ParsesAs("17:00", "17:00") && ParsesAs("8:05", "08:05") && ParsesAs("1700", "17:00") && ParsesAs("17", "17:00") && ParsesAs("7", "07:00")
            && ParsesAs("5pm", "17:00") && ParsesAs("5:30 PM", "17:30") && ParsesAs("12am", "00:00") && ParsesAs("25:00", null) && ParsesAs("", null) && ParsesAs("late", null)
            && !Lasted(Dark, Bright, TimeSpan.FromSeconds(1.6)) && Lasted(Dark, Bright, TimeSpan.FromSeconds(3)) && !Lasted(Dark, Dark, TimeSpan.FromHours(1))
            && LightFor(Bright, 2) == 0 && LightFor(Dark, 1) == 1 && LightFor(Dark, 2) == 2 && LightFor(0, 1) == -1 && LightFor(3, 1) == -1
            && Backlight.SetArgument(0x00250201, 0) == 0x100 && Backlight.SetArgument(0x00050231, 2) == 0x32;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("/test")) return SelfCheck() ? 0 : 1;
        bool first;
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AutoBacklight.Show", out first);
        if (!first) { show.Set(); return 0; }   // already running: bring that window up instead
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var app = new App(args.Contains("/hidden"));
        application.SessionEnding += delegate { app.quitting = true; };
        ThreadPool.RegisterWaitForSingleObject(show, delegate { app.window.Dispatcher.BeginInvoke(new Action(app.Show)); }, null, -1, false);
        application.Run();
        app.tray.Dispose();
        return 0;
    }

    App(bool hidden)
    {
        window = (Window)XamlReader.Load(Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"));
        room = Find<TextBlock>("Room"); sensorText = Find<TextBlock>("Sensor"); status = Find<TextBlock>("Status");
        DrawKeys(Find<Canvas>("Keys"));

        darkLight = Equals(Registry.GetValue(Settings, "DarkLight", 1), 2) ? 2 : 1;
        Find<RadioButton>(darkLight == 2 ? "High" : "Low").IsChecked = true;
        Find<RadioButton>("Low").Checked += delegate { Choose(1); };
        Find<RadioButton>("High").Checked += delegate { Choose(2); };

        timeError = Find<TextBlock>("TimeError"); onBox = Find<TextBox>("OnAt"); offBox = Find<TextBox>("OffAt");
        if (!ParseTime(Convert.ToString(Registry.GetValue(Settings, "OnAt", "")), out onAt)) onAt = TimeSpan.FromHours(17);
        if (!ParseTime(Convert.ToString(Registry.GetValue(Settings, "OffAt", "")), out offAt)) offAt = TimeSpan.FromHours(8);
        onBox.Text = TimeText(onAt); offBox.Text = TimeText(offAt);
        foreach (var box in new[] { onBox, offBox })
        {
            box.LostKeyboardFocus += delegate { SaveTimes(); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) SaveTimes(); };
        }
        window.MouseDown += delegate { Keyboard.ClearFocus(); };   // clicking away finishes a time

        byTime = Equals(Registry.GetValue(Settings, "ByTime", 0), 1);
        Find<RadioButton>(byTime ? "ByTime" : "ByRoom").IsChecked = true;
        ShowMode();
        Find<RadioButton>("ByRoom").Checked += delegate { ChooseMode(false); };
        Find<RadioButton>("ByTime").Checked += delegate { ChooseMode(true); };

        var startup = Find<CheckBox>("Startup");
        string command = "\"" + Assembly.GetExecutingAssembly().Location + "\" /hidden";
        startup.IsChecked = command.Equals(Registry.GetValue(RunKey, "AutoBacklight", null) as string, StringComparison.OrdinalIgnoreCase);   // not ticked if the app was moved
        RoutedEventHandler save = delegate
        {
            if (startup.IsChecked == true) Registry.SetValue(RunKey, "AutoBacklight", command);
            else using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) run.DeleteValue("AutoBacklight", false);
        };
        startup.Checked += save; startup.Unchecked += save;   // not Click, which screen readers don't raise

        var icon = DrawIcon();
        window.Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        tray = new Forms.NotifyIcon { Icon = icon, Text = "Auto Backlight", Visible = true, ContextMenu = new Forms.ContextMenu() };
        tray.ContextMenu.MenuItems.Add("Open Auto Backlight", delegate { Show(); });
        tray.ContextMenu.MenuItems.Add("Quit app", delegate { Quit(); });
        tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Show(); };

        Find<Button>("Quit").Click += delegate { Quit(); };
        window.Closing += (s, e) => { if (!quitting) { e.Cancel = true; window.Hide(); } };
        window.SourceInitialized += delegate { int on = 1; DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref on, 4); };   // dark title bar
        window.Activated += delegate { SetPace(); Ask(); };
        window.Deactivated += delegate { SetPace(); };

        sensor.Read += value => window.Dispatcher.BeginInvoke(new Action(() => Receive(value)));
        SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) window.Dispatcher.BeginInvoke(new Action(CheckNewRoom)); };
        SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionUnlock) window.Dispatcher.BeginInvoke(new Action(CheckNewRoom)); };
        timer.Tick += delegate { Ask(); };
        SetPace();
        if (hidden) Ask(); else Show();
    }

    T Find<T>(string name) where T : class { return (T)window.FindName(name); }

    /// The laptop may have been carried into another room, so check every second for a while.
    void CheckNewRoom() { quickUntil = DateTime.Now.AddSeconds(10); Ask(); }

    /// Every second while the window is in front, just after unlocking or waking, or while a change is being confirmed. Otherwise once a minute.
    void SetPace()
    {
        var pace = TimeSpan.FromSeconds(window.IsActive || level != settled || DateTime.Now < quickUntil ? 1 : 60);
        if (timer.IsEnabled && timer.Interval == pace) return;
        timer.Stop(); timer.Interval = pace; timer.Start();
    }

    void Show() { window.Show(); window.WindowState = WindowState.Normal; window.Activate(); }

    void Quit() { quitting = true; sensor.Reset(); Application.Current.Shutdown(); }

    void Ask()
    {
        SetPace();
        if (byTime)
        {
            level = InHours(DateTime.Now.TimeOfDay, onAt, offAt) ? Dark : Bright;
            // As with the sensor, act only on a change, so Fn+Space is left alone in between.
            if (level != settled) { settled = level; ApplyLight(); }
            Render();
            return;
        }
        if (waiting)
        {
            if (DateTime.Now - asked < TimeSpan.FromSeconds(10)) return;   // finding the sensor can take most of this
            sensor.Reset();
            sensorProblem = "The brightness sensor is not answering. Trying again.";
        }
        waiting = true;
        asked = DateTime.Now;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string problem = null;
            try { if (!sensor.Request()) problem = "This laptop has no brightness sensor that Windows can read."; }
            catch (Exception e) { sensor.Reset(); problem = "The brightness sensor could not be read: " + e.Message; }
            if (problem != null) window.Dispatcher.BeginInvoke(new Action(() => { waiting = false; if (!byTime) sensorProblem = problem; Render(); }));
        });
        Render();
    }

    void Receive(int value)
    {
        if (!waiting) return;
        waiting = false;
        sensor.Release();
        if (byTime) return;   // switched to set times while the sensor was answering
        sensorProblem = null;
        lastRead = DateTime.Now;
        if (value != level) { level = value; changed = DateTime.Now; }
        // Nothing happens without a change, so a level set with Fn+Space is left alone until then.
        if (Lasted(level, settled, DateTime.Now - changed)) { settled = level; ApplyLight(); }
        SetPace();
        Render();
    }

    void ShowMode()
    {
        Find<TextBlock>("RoomOptions").Visibility = byTime ? Visibility.Collapsed : Visibility.Visible;
        Find<StackPanel>("TimeOptions").Visibility = byTime ? Visibility.Visible : Visibility.Collapsed;
    }

    void ChooseMode(bool times)
    {
        byTime = times;
        Registry.SetValue(Settings, "ByTime", times ? 1 : 0);
        level = settled = 0;   // decide afresh
        sensorProblem = null;
        lastRead = default(DateTime);
        ShowMode();
        Ask();
    }

    void SaveTimes()
    {
        TimeSpan on, off;
        bool onValid = ParseTime(onBox.Text, out on), offValid = ParseTime(offBox.Text, out off);
        string problem = !onValid ? "The on time was not changed. Use a time like 17:00."
            : !offValid ? "The off time was not changed. Use a time like 08:00."
            : on == off ? "The times were not changed. On and off need to be different." : null;
        timeError.Text = problem ?? "";
        timeError.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        if (problem != null)
        {
            var peer = UIElementAutomationPeer.FromElement(timeError);
            if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            return;
        }
        onAt = on; offAt = off;
        onBox.Text = TimeText(on); offBox.Text = TimeText(off);
        Registry.SetValue(Settings, "OnAt", onBox.Text);
        Registry.SetValue(Settings, "OffAt", offBox.Text);
        if (byTime) Ask();
    }

    void Choose(int light)
    {
        darkLight = light;
        Registry.SetValue(Settings, "DarkLight", light);
        if (settled == Dark) ApplyLight();
        Render();
    }

    void ApplyLight()
    {
        int light = LightFor(settled, darkLight);
        if (light < 0) return;
        try { Backlight.Level = light; lightProblem = null; }
        catch (Win32Exception e)
        {
            lightProblem = "The keyboard light could not be changed: " + e.Message;
            settled = 0;   // not done, so try again in a second
            SetPace();
        }
    }

    void Render()
    {
        int light = -1;
        string readProblem = null;
        try { light = Backlight.Level; }
        catch (Win32Exception e) { readProblem = "The keyboard light could not be read: " + e.Message; }

        string heading = byTime ? (level == Dark ? "On until " + TimeText(offAt) : "Off until " + TimeText(onAt)) : level == Bright ? "Bright room" : level == Dark ? "Dark room" : level == 0 ? (sensorProblem == null ? "Reading the room" : "No reading") : "Unknown reading";
        if (room.Text != heading)
        {
            room.Text = heading;
            var peer = UIElementAutomationPeer.FromElement(room);
            if (peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        sensorText.Text = byTime || level == 0 ? "" : "Sensor reads " + level;
        string lightText = light >= 0 && light < LightNames.Length ? "Keyboard light is " + LightNames[light] : "";
        status.Text = sensorProblem ?? lightProblem ?? readProblem ?? (lastRead == default(DateTime) ? lightText : lightText + ", checked at " + lastRead.ToString("HH:mm:ss"));
        tray.Text = level == 0 ? "Auto Backlight" : heading + ", " + lightText.ToLowerInvariant();

        if (light == drawn) return;
        drawn = light;
        foreach (var letter in letters)
        {
            letter.Foreground = Brush(light == 2 ? "#FFFFFF" : light == 1 ? "#C2C9CF" : "#45494D");
            letter.Effect = light > 0 ? new DropShadowEffect { Color = Colors.White, BlurRadius = light == 2 ? 20 : 8, ShadowDepth = 0 } : null;
        }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    static SolidColorBrush Brush(string color) { return (SolidColorBrush)new BrushConverter().ConvertFromString(color); }

    /// The middle of a ThinkPad keyboard, with the pointing stick between G, H and B. Keys run past every edge to fill the pane.
    void DrawKeys(Canvas canvas)
    {
        DrawRow(canvas, "WERTYUIOP", -20, -46);
        DrawRow(canvas, "SDFGHJKL", -5, 16);
        DrawRow(canvas, "ZXCVBNM,.", -36, 78);
        DrawRow(canvas, "  ", -52, 140);
        DrawKey(canvas, "", 72, 140, 304);   // space bar
        DrawRow(canvas, "  ", 382, 140);
        var stick = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = Brush("#D3222A"), Stroke = Brush("#17181A"), StrokeThickness = 2 };
        Canvas.SetLeft(stick, 230); Canvas.SetTop(stick, 65);
        canvas.Children.Add(stick);
    }

    void DrawRow(Canvas canvas, string keys, double left, double top)
    {
        foreach (char key in keys) { DrawKey(canvas, key.ToString(), left, top, 56); left += 62; }
    }

    void DrawKey(Canvas canvas, string text, double left, double top, double width)
    {
        var letter = new TextBlock { Text = text, FontSize = 17, Margin = new Thickness(10, 6, 0, 0) };
        var cap = new Border { Width = width, Height = 56, CornerRadius = new CornerRadius(5, 5, 9, 9), Background = Brush("#2A2C2F"), BorderBrush = Brush("#3C3F43"), BorderThickness = new Thickness(1), Child = letter };
        Canvas.SetLeft(cap, left); Canvas.SetTop(cap, top);
        canvas.Children.Add(cap);
        letters.Add(letter);
    }

    static Drawing.Icon DrawIcon()
    {
        using (var image = new Drawing.Bitmap(32, 32))
        using (var g = Drawing.Graphics.FromImage(image))
        using (var key = new Drawing.SolidBrush(Drawing.Color.FromArgb(42, 44, 47)))
        using (var edge = new Drawing.Pen(Drawing.Color.White, 2))
        using (var stick = new Drawing.SolidBrush(Drawing.Color.FromArgb(230, 40, 48)))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillRectangle(key, 2, 2, 28, 28);
            g.DrawRectangle(edge, 2, 2, 28, 28);
            g.FillEllipse(stick, 9, 9, 14, 14);
            return Drawing.Icon.FromHandle(image.GetHicon());
        }
    }
}
