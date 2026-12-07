using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace UrlGlass
{
    // 玻璃质感由 WPF 半透明渐变、高光描边与投影实现。
    // 分层窗口(AllowsTransparency)的透明边缘若启用 DWM Acrylic/Mica，会被渲染成纯黑矩形框，因此这里只设置深色模式。
    internal static class Glass
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void Enable(Window window)
        {
            EventHandler handler = null;
            handler = delegate(object sender, EventArgs e)
            {
                window.SourceInitialized -= handler;
                Apply(window);
            };
            window.SourceInitialized += handler;
        }

        private static void Apply(Window window)
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            int dark = 1;
            try
            {
                DwmSetWindowAttribute(hwnd, 20, ref dark, 4);        // DWMWA_USE_IMMERSIVE_DARK_MODE
            }
            catch (Exception)
            {
            }
        }
    }

    // 软件图标：使用编译进 exe 的 app.ico，窗口图标与自定义标题栏都从这里取。
    internal static class AppIcon
    {
        private static ImageSource cached;

        public static ImageSource Get()
        {
            if (cached != null)
            {
                return cached;
            }
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                foreach (string name in assembly.GetManifestResourceNames())
                {
                    if (name.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream stream = assembly.GetManifestResourceStream(name))
                        {
                            if (stream != null)
                            {
                                IconBitmapDecoder decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                                BitmapFrame best = null;
                                foreach (BitmapFrame frame in decoder.Frames)
                                {
                                    if (best == null || frame.PixelWidth > best.PixelWidth)
                                    {
                                        best = frame;
                                    }
                                }
                                cached = best;
                            }
                        }
                        break;
                    }
                }
            }
            catch (Exception)
            {
            }
            return cached;
        }
    }

    // 无边框分层窗口默认既不能拖边缘缩放，最大化时也会盖住任务栏。
    // 这里补齐 Win32 命中测试、系统缩放命令与最大化区域修正。
    internal static class WindowSizer
    {
        private const int WmGetMinMaxInfo = 0x0024;
        private const int WmNcHitTest = 0x0084;
        private const int WmNcLButtonDown = 0x00A1;
        private const int WmSysCommand = 0x0112;
        private const int ScSize = 0xF000;

        private const int HtLeft = 10;
        private const int HtRight = 11;
        private const int HtTop = 12;
        private const int HtTopLeft = 13;
        private const int HtTopRight = 14;
        private const int HtBottom = 15;
        private const int HtBottomLeft = 16;
        private const int HtBottomRight = 17;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public NativePoint Reserved;
            public NativePoint MaxSize;
            public NativePoint MaxPosition;
            public NativePoint MinTrackSize;
            public NativePoint MaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        public static void Enable(Window window, Grid root, Border shell, Button maxButton,
                                  double normalMargin, double normalRadius, double edge)
        {
            EventHandler onState = null;
            onState = delegate(object sender, EventArgs e)
            {
                ApplyState(window, root, shell, maxButton, normalMargin, normalRadius);
            };
            window.StateChanged += onState;

            EventHandler onInit = null;
            onInit = delegate(object sender, EventArgs e)
            {
                window.SourceInitialized -= onInit;
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                HwndSource source = HwndSource.FromHwnd(hwnd);
                if (source != null)
                {
                    HwndSourceHook hook = delegate(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
                    {
                        return WndProc(window, h, msg, wParam, lParam, edge, ref handled);
                    };
                    source.AddHook(hook);
                }
                ApplyState(window, root, shell, maxButton, normalMargin, normalRadius);
            };
            window.SourceInitialized += onInit;
        }

        private static void ApplyState(Window window, Grid root, Border shell, Button maxButton,
                                       double normalMargin, double normalRadius)
        {
            bool maximized = window.WindowState == WindowState.Maximized;
            if (root != null)
            {
                root.Margin = new Thickness(maximized ? 0 : normalMargin);
            }
            if (shell != null)
            {
                shell.CornerRadius = new CornerRadius(maximized ? 0 : normalRadius);
                shell.Effect = maximized ? null : new DropShadowEffect
                {
                    BlurRadius = 30,
                    ShadowDepth = 0,
                    Direction = 270,
                    Opacity = 0.62,
                    Color = Colors.Black
                };
            }
            if (maxButton != null)
            {
                TextBlock label = maxButton.Content as TextBlock;
                if (label != null)
                {
                    label.Text = maximized ? "❐" : "□";
                }
                maxButton.ToolTip = maximized ? "还原" : "最大化";
            }
        }

        private static int SizeDirection(int hit)
        {
            switch (hit)
            {
                case HtLeft: return 1;
                case HtRight: return 2;
                case HtTop: return 3;
                case HtTopLeft: return 4;
                case HtTopRight: return 5;
                case HtBottom: return 6;
                case HtBottomLeft: return 7;
                case HtBottomRight: return 8;
                default: return 0;
            }
        }

        private static IntPtr WndProc(Window window, IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam,
                                      double edge, ref bool handled)
        {
            if (msg == WmNcHitTest && window.WindowState != WindowState.Maximized)
            {
                int raw = unchecked((int)lParam.ToInt64());
                int screenX = unchecked((short)(raw & 0xFFFF));
                int screenY = unchecked((short)((raw >> 16) & 0xFFFF));
                try
                {
                    Point p = window.PointFromScreen(new Point(screenX, screenY));
                    double w = window.ActualWidth;
                    double h = window.ActualHeight;
                    if (p.X >= 0 && p.Y >= 0 && p.X <= w && p.Y <= h)
                    {
                        bool left = p.X < edge;
                        bool right = p.X > w - edge;
                        bool top = p.Y < edge;
                        bool bottom = p.Y > h - edge;
                        int hit = 0;
                        if (top && left) hit = HtTopLeft;
                        else if (top && right) hit = HtTopRight;
                        else if (bottom && left) hit = HtBottomLeft;
                        else if (bottom && right) hit = HtBottomRight;
                        else if (left) hit = HtLeft;
                        else if (right) hit = HtRight;
                        else if (top) hit = HtTop;
                        else if (bottom) hit = HtBottom;
                        if (hit != 0)
                        {
                            handled = true;
                            return new IntPtr(hit);
                        }
                    }
                }
                catch (Exception)
                {
                }
                return IntPtr.Zero;
            }

            if (msg == WmNcLButtonDown && window.WindowState != WindowState.Maximized)
            {
                int direction = SizeDirection(wParam.ToInt32());
                if (direction != 0)
                {
                    handled = true;
                    SendMessage(hwnd, WmSysCommand, new IntPtr(ScSize + direction), lParam);
                    return IntPtr.Zero;
                }
                return IntPtr.Zero;
            }

            if (msg == WmGetMinMaxInfo)
            {
                try
                {
                    MinMaxInfo info = (MinMaxInfo)Marshal.PtrToStructure(lParam, typeof(MinMaxInfo));
                    IntPtr monitor = MonitorFromWindow(hwnd, 2);      // MONITOR_DEFAULTTONEAREST
                    MonitorInfo mi = new MonitorInfo();
                    mi.Size = Marshal.SizeOf(typeof(MonitorInfo));
                    if (GetMonitorInfo(monitor, ref mi))
                    {
                        info.MaxPosition.X = mi.Work.Left - mi.Monitor.Left;
                        info.MaxPosition.Y = mi.Work.Top - mi.Monitor.Top;
                        info.MaxSize.X = mi.Work.Right - mi.Work.Left;
                        info.MaxSize.Y = mi.Work.Bottom - mi.Work.Top;
                    }
                    double dpi = 1.0;
                    PresentationSource ps = PresentationSource.FromVisual(window);
                    if (ps != null && ps.CompositionTarget != null)
                    {
                        dpi = ps.CompositionTarget.TransformToDevice.M11;
                    }
                    info.MinTrackSize.X = (int)(window.MinWidth * dpi);
                    info.MinTrackSize.Y = (int)(window.MinHeight * dpi);
                    Marshal.StructureToPtr(info, lParam, false);
                    handled = true;
                }
                catch (Exception)
                {
                }
                return IntPtr.Zero;
            }
            return IntPtr.Zero;
        }
    }

    // 通用界面资源：配色、字体、圆角玻璃按钮模板。
    internal static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Microsoft YaHei UI, Segoe UI");

        public static SolidColorBrush Brush(uint argb)
        {
            Color c = Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color ColorOf(uint argb)
        {
            return Brush(argb).Color;
        }

        public static LinearGradientBrush Gradient(uint top, uint bottom)
        {
            return new LinearGradientBrush(ColorOf(top), ColorOf(bottom), new Point(0, 0), new Point(1, 1));
        }

        public static LinearGradientBrush AccentGradient(uint rgb)
        {
            Color accent = ColorOf(rgb);
            Color a = Color.FromArgb(0x4A, accent.R, accent.G, accent.B);
            Color b = Color.FromArgb(0x18, accent.R, accent.G, accent.B);
            return new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1));
        }

        public static TextBlock Txt(string text, double size, uint color, bool bold)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = size;
            t.FontFamily = Font;
            t.Foreground = Brush(color);
            t.FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal;
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.None;
            return t;
        }

        public static Border Shell()
        {
            Border border = new Border();
            border.CornerRadius = new CornerRadius(18);
            border.BorderThickness = new Thickness(1);
            border.BorderBrush = Brush(0x55FFFFFF);
            border.Background = Gradient(0xC0203350, 0xB00A1120);
            border.Effect = new DropShadowEffect
            {
                BlurRadius = 30,
                ShadowDepth = 0,
                Direction = 270,
                Opacity = 0.62,
                Color = Colors.Black
            };
            return border;
        }

        public static Border TopLine()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(1, 0);
            g.GradientStops.Add(new GradientStop(ColorOf(0x00FFFFFF), 0.0));
            g.GradientStops.Add(new GradientStop(ColorOf(0x70FFFFFF), 0.5));
            g.GradientStops.Add(new GradientStop(ColorOf(0x00FFFFFF), 1.0));
            Border line = new Border();
            line.Height = 1;
            line.Background = g;
            return line;
        }

        // 自定义模板，去掉系统按钮的方形外观，做出圆角玻璃质感。
        private static ControlTemplate ButtonTemplate(double radius, uint hoverBackground)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border), "Bd");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = RelativeSource.TemplatedParent });
            border.AppendChild(content);
            template.VisualTree = border;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Brush(hoverBackground), "Bd"));
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, Brush(0x8CFFFFFF), "Bd"));
            template.Triggers.Add(hover);

            Trigger pressed = new Trigger();
            pressed.Property = ButtonBase.IsPressedProperty;
            pressed.Value = true;
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.82, "Bd"));
            template.Triggers.Add(pressed);

            return template;
        }

        public static Button ActionButton(string badge, string title, string subtitle, uint accent, RoutedEventHandler onClick)
        {
            Button button = new Button();
            button.Height = 66;
            button.Margin = new Thickness(0, 0, 0, 12);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Cursor = Cursors.Hand;
            button.Background = AccentGradient(accent);
            button.BorderBrush = Brush(0x33FFFFFF);
            button.Template = ButtonTemplate(12, 0x3C6FB6FF);

            Grid grid = new Grid();
            grid.Margin = new Thickness(16, 0, 16, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Color ac = ColorOf(accent);
            Border badgeBox = new Border();
            badgeBox.Width = 36;
            badgeBox.Height = 36;
            badgeBox.CornerRadius = new CornerRadius(11);
            badgeBox.Background = new SolidColorBrush(Color.FromArgb(0x48, ac.R, ac.G, ac.B));
            badgeBox.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, ac.R, ac.G, ac.B));
            badgeBox.BorderThickness = new Thickness(1);
            TextBlock badgeText = Txt(badge, 15, 0xFFF4FAFF, true);
            badgeText.HorizontalAlignment = HorizontalAlignment.Center;
            badgeText.VerticalAlignment = VerticalAlignment.Center;
            badgeBox.Child = badgeText;
            Grid.SetColumn(badgeBox, 0);

            StackPanel labels = new StackPanel();
            labels.VerticalAlignment = VerticalAlignment.Center;
            labels.Margin = new Thickness(14, 0, 0, 0);
            labels.Children.Add(Txt(title, 15, 0xFFF3F8FF, true));
            TextBlock sub = Txt(subtitle, 11, 0xB9C6D9EC, false);
            sub.Margin = new Thickness(0, 3, 0, 0);
            labels.Children.Add(sub);
            Grid.SetColumn(labels, 1);

            grid.Children.Add(badgeBox);
            grid.Children.Add(labels);
            button.Content = grid;
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            button.Click += onClick;
            return button;
        }

        public static Button SmallButton(string text, bool primary, RoutedEventHandler onClick)
        {
            Button button = new Button();
            button.Width = primary ? 136 : 88;
            button.Height = 38;
            button.Cursor = Cursors.Hand;
            button.Background = primary ? (Brush)AccentGradient(0xFF7CD8FF) : Brush(0x1AFFFFFF);
            button.BorderBrush = primary ? Brush(0x668CDFFF) : Brush(0x30FFFFFF);
            button.Template = ButtonTemplate(10, primary ? 0x4C8AD4FFu : 0x2EFFFFFFu);
            TextBlock label = Txt(text, 13, 0xFFF2F8FF, primary);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            button.Content = label;
            button.Click += onClick;
            return button;
        }

        public static Button ChromeButton(string glyph, bool isClose, RoutedEventHandler onClick)
        {
            Button button = new Button();
            button.Width = 36;
            button.Height = 28;
            button.Cursor = Cursors.Hand;
            button.Background = Brush(0x00FFFFFF);
            button.BorderBrush = Brush(0x00FFFFFF);
            button.Template = ButtonTemplate(8, isClose ? 0xBBE05252 : 0x30FFFFFF);
            TextBlock label = Txt(glyph, 13, 0xDBE7F2FF, false);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            button.Content = label;
            button.Click += onClick;
            return button;
        }
    }

    // 网址列表的读写与解析。默认列表已编译进 exe（嵌入资源），用户数据保存在 %APPDATA%\UrlGlass\urls.txt。
    internal static class UrlList
    {
        private const string FallbackList =
            "# 每行一个网址，# 开头的行为注释，空行会被忽略\n" +
            "# 可以不写 https://，程序会自动补全\n" +
            "www.baidu.com\n" +
            "https://www.bing.com\n" +
            "https://github.com\n";

        public static string FilePath()
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string local = Path.Combine(dir, "urls.txt");
            if (File.Exists(local))
            {
                return local;                         // 兼容旧版放在 exe 旁边的列表
            }
            string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UrlGlass");
            Directory.CreateDirectory(app);
            return Path.Combine(app, "urls.txt");
        }

        public static string DefaultText()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                foreach (string name in assembly.GetManifestResourceNames())
                {
                    if (name.EndsWith("urls.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream stream = assembly.GetManifestResourceStream(name))
                        {
                            if (stream != null)
                            {
                                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                                {
                                    return reader.ReadToEnd();
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return FallbackList;
        }

        public static void EnsureFile(string path)
        {
            if (!File.Exists(path))
            {
                Write(path, DefaultText());
            }
        }

        public static string Read(string path)
        {
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
        }

        public static void Write(string path, string text)
        {
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        private static string Normalize(string line)
        {
            if (!Regex.IsMatch(line, "^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase))
            {
                return "https://" + line;
            }
            return line;
        }

        private static bool IsValid(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                   !string.IsNullOrEmpty(uri.Host);
        }

        // 按记事本里的原始行顺序返回网址，不做任何排序或改写。
        // 列表下标即「隐藏序号」：第 1 条有效网址为 1，依次递增；只用于上一条 / 下一条 / 跳转，不写入文件。
        public static List<string> Parse(string text)
        {
            List<string> result = new List<string>();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                {
                    continue;
                }
                string url = Normalize(line);
                if (IsValid(url))
                {
                    result.Add(url);
                }
            }
            return result;
        }

        // 从任意混乱文本里找出网址：支持带协议或 www. 开头，也支持裸域名；排除空白、中文与常见标点。
        private static readonly Regex UrlInText = new Regex(
            @"(?:https?://|www\.)[^\s<>""'，。；：、！？\u4e00-\u9fff]+" +
            @"|[A-Za-z0-9][A-Za-z0-9.-]*\.[A-Za-z]{2,}(?:/[^\s<>""'，。；：、！？\u4e00-\u9fff]*)?",
            RegexOptions.IgnoreCase);

        // 按网址在文本中出现的先后顺序提取，不做字母排序、不去重、不改写文本来源。
        public static List<string> Extract(string text)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }
            foreach (Match match in UrlInText.Matches(text))
            {
                string url = match.Value.TrimEnd(',', '.', ';', ':', '!', '?', '"', '\'', '，', '。', '；', '：', '、', '！', '？');
                if (url.Length == 0)
                {
                    continue;
                }
                string normalized = Normalize(url);
                if (IsValid(normalized))
                {
                    result.Add(normalized);
                }
            }
            return result;
        }

    }

    // 记住上次所在位置：序号与当时的网址一起保存到 %APPDATA%\UrlGlass\state.txt。
    internal static class UrlState
    {
        public static string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UrlGlass");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "state.txt");
        }

        public static void Save(int index, string url)
        {
            try
            {
                UrlList.Write(FilePath(), index.ToString() + "\n" + (url ?? "") + "\n");
            }
            catch (Exception)
            {
            }
        }

        // 先按网址找回位置（列表被增删或调整顺序时仍准确），找不到再退回序号。
        public static int Resolve(List<string> urls)
        {
            if (urls == null || urls.Count == 0)
            {
                return 0;
            }
            try
            {
                string path = FilePath();
                if (!File.Exists(path))
                {
                    return 0;
                }
                string[] lines = File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                int remembered;
                if (!int.TryParse(lines[0].Trim(), out remembered))
                {
                    return 0;
                }
                string url = lines.Length > 1 ? lines[1].Trim() : "";
                if (url.Length > 0)
                {
                    if (remembered >= 0 && remembered < urls.Count && urls[remembered] == url)
                    {
                        return remembered;
                    }
                    int found = urls.IndexOf(url);
                    if (found >= 0)
                    {
                        return found;
                    }
                }
                return remembered >= 0 && remembered < urls.Count ? remembered : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }

    internal sealed class MainWindow : Window
    {
        private readonly List<string> urls = new List<string>();
        private readonly string filePath;
        private int index = 0;
        private TextBlock counter;
        private TextBlock currentUrl;
        private TextBlock hint;
        private TextBlock fileInfo;
        private TextBlock status;
        private TextBox jumpBox;
        private Grid rootGrid;
        private Border shellBorder;
        private Button maxButton;

        public MainWindow()
        {
            Title = "网址跳转助手";
            Width = 520;
            Height = 700;
            MinWidth = 520;
            MinHeight = 560;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            FontFamily = Ui.Font;
            Icon = AppIcon.Get();
            Glass.Enable(this);

            Content = BuildUi();
            WindowSizer.Enable(this, rootGrid, shellBorder, maxButton, 26, 18, 32);
            filePath = UrlList.FilePath();
            UrlList.EnsureFile(filePath);
            Reload();
            PreviewKeyDown += OnShortcut;
            Closed += delegate(object s, EventArgs e) { SavePosition(); };
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private UIElement BuildUi()
        {
            rootGrid = new Grid();
            rootGrid.Margin = new Thickness(26);
            rootGrid.Background = Brushes.Transparent;   // 透明外圈也接收鼠标，用于边缘拖拽缩放
            Grid root = rootGrid;

            shellBorder = Ui.Shell();
            Border shell = shellBorder;
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shell.Child = layout;

            Grid titleBar = new Grid();
            titleBar.Background = Ui.Brush(0x12FFFFFF);
            titleBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    ToggleMaximize();
                    return;
                }
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };

            StackPanel brand = new StackPanel();
            brand.Orientation = Orientation.Horizontal;
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.Margin = new Thickness(20, 0, 0, 0);
            ImageSource iconSource = AppIcon.Get();
            if (iconSource != null)
            {
                Image logo = new Image();
                logo.Source = iconSource;
                logo.Width = 20;
                logo.Height = 20;
                logo.Stretch = Stretch.Uniform;
                logo.Margin = new Thickness(0, 0, 10, 0);
                logo.VerticalAlignment = VerticalAlignment.Center;
                brand.Children.Add(logo);
            }
            else
            {
                Border dot = new Border();
                dot.Width = 9;
                dot.Height = 9;
                dot.CornerRadius = new CornerRadius(4.5);
                dot.Background = Ui.Gradient(0xFF7BE0FF, 0xFF9B8CFF);
                dot.Margin = new Thickness(0, 0, 10, 0);
                brand.Children.Add(dot);
            }
            StackPanel titles = new StackPanel();
            titles.Children.Add(Ui.Txt("网址跳转助手", 14, 0xFFF4F9FF, true));
            TextBlock sub = Ui.Txt("GLASS URL LAUNCHER", 9, 0x8FA9C6E6, false);
            sub.Margin = new Thickness(0, 1, 0, 0);
            titles.Children.Add(sub);
            brand.Children.Add(titles);
            titleBar.Children.Add(brand);

            StackPanel chrome = new StackPanel();
            chrome.Orientation = Orientation.Horizontal;
            chrome.HorizontalAlignment = HorizontalAlignment.Right;
            chrome.VerticalAlignment = VerticalAlignment.Center;
            chrome.Margin = new Thickness(0, 0, 12, 0);
            chrome.Children.Add(Ui.ChromeButton("—", false, delegate(object s, RoutedEventArgs e) { WindowState = WindowState.Minimized; }));
            maxButton = Ui.ChromeButton("□", false, delegate(object s, RoutedEventArgs e) { ToggleMaximize(); });
            maxButton.Margin = new Thickness(6, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(maxButton, "最大化");
            chrome.Children.Add(maxButton);
            Button close = Ui.ChromeButton("×", true, delegate(object s, RoutedEventArgs e) { Close(); });
            close.Margin = new Thickness(6, 0, 0, 0);
            chrome.Children.Add(close);
            titleBar.Children.Add(chrome);
            Grid.SetRow(titleBar, 0);

            Border topLine = Ui.TopLine();
            Grid.SetRow(topLine, 1);

            StackPanel body = new StackPanel();
            body.Margin = new Thickness(22, 20, 22, 16);

            Button clear = Ui.SmallButton("清空网址", false, OnClear);
            clear.Width = double.NaN;
            clear.HorizontalAlignment = HorizontalAlignment.Stretch;
            clear.Height = 36;
            clear.Margin = new Thickness(0, 0, 0, 14);
            clear.Background = Ui.Brush(0x1CFF8A8A);
            clear.BorderBrush = Ui.Brush(0x55FF9A9A);
            clear.ToolTip = "一键清除已填充的全部网址（列表文件会被置空）";
            TextBlock clearLabel = clear.Content as TextBlock;
            if (clearLabel != null)
            {
                clearLabel.Foreground = Ui.Brush(0xFFFFCFCF);
            }
            System.Windows.Automation.AutomationProperties.SetName(clear, "清空网址");
            body.Children.Add(clear);

            Border card = new Border();
            card.CornerRadius = new CornerRadius(14);
            card.BorderThickness = new Thickness(1);
            card.BorderBrush = Ui.Brush(0x33FFFFFF);
            card.Background = Ui.Gradient(0x5A244268, 0x480D1628);
            card.Padding = new Thickness(16, 14, 16, 14);
            card.Margin = new Thickness(0, 0, 0, 18);

            StackPanel cardContent = new StackPanel();
            Grid cardHead = new Grid();
            cardHead.Children.Add(Ui.Txt("当前网址", 11, 0xA9C1DCE8, false));
            counter = Ui.Txt("0 / 0", 11, 0xFF8EDCFF, true);
            counter.HorizontalAlignment = HorizontalAlignment.Right;
            cardHead.Children.Add(counter);
            cardContent.Children.Add(cardHead);

            currentUrl = Ui.Txt("暂无网址", 16, 0xFFF5F9FF, true);
            currentUrl.Margin = new Thickness(0, 10, 0, 0);
            currentUrl.MinHeight = 42;
            cardContent.Children.Add(currentUrl);

            hint = Ui.Txt("", 10.5, 0x9FB4CEE0, false);
            hint.Margin = new Thickness(0, 6, 0, 0);
            cardContent.Children.Add(hint);
            card.Child = cardContent;
            body.Children.Add(card);

            body.Children.Add(Ui.ActionButton("填", "填充网址", "打开内置记事本，编辑网址并保存退出", 0xFF7CD8FF, OnFill));
            body.Children.Add(Ui.ActionButton("开", "打开网址", "用默认浏览器打开当前这一条网址", 0xFFA99BFF, OnOpen));

            Border nav = new Border();
            nav.CornerRadius = new CornerRadius(12);
            nav.BorderThickness = new Thickness(1);
            nav.BorderBrush = Ui.Brush(0x30FFFFFF);
            nav.Background = Ui.Brush(0x1C0A1628);
            nav.Padding = new Thickness(10, 9, 10, 10);
            nav.Margin = new Thickness(0, 0, 0, 12);
            StackPanel navContent = new StackPanel();
            TextBlock navCaption = Ui.Txt("快捷导航 · 序号按填写顺序隐含分配，输入序号可跳转", 10, 0x93AECBE6, false);
            navCaption.Margin = new Thickness(2, 0, 0, 8);
            navContent.Children.Add(navCaption);

            Grid navRow = new Grid();
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button prev = Ui.SmallButton("上一个网址", false, OnPrev);
            prev.Width = 108;
            prev.Margin = new Thickness(0, 0, 8, 0);
            System.Windows.Automation.AutomationProperties.SetName(prev, "上一个网址");
            Grid.SetColumn(prev, 0);

            StackPanel jumpInput = new StackPanel();
            jumpInput.Orientation = Orientation.Horizontal;
            jumpInput.HorizontalAlignment = HorizontalAlignment.Center;
            jumpInput.VerticalAlignment = VerticalAlignment.Center;
            TextBlock before = Ui.Txt("第", 11, 0xB9C6D9EC, false);
            before.VerticalAlignment = VerticalAlignment.Center;
            before.Margin = new Thickness(0, 0, 5, 0);
            jumpInput.Children.Add(before);

            Border boxFrame = new Border();
            boxFrame.Width = 48;
            boxFrame.Height = 30;
            boxFrame.CornerRadius = new CornerRadius(8);
            boxFrame.BorderThickness = new Thickness(1);
            boxFrame.BorderBrush = Ui.Brush(0x668CDFFF);
            boxFrame.Background = Ui.Brush(0x380A1424);
            jumpBox = new TextBox();
            jumpBox.Width = 46;
            jumpBox.Height = 28;
            jumpBox.Background = Brushes.Transparent;
            jumpBox.BorderThickness = new Thickness(0);
            jumpBox.Foreground = Ui.Brush(0xFFF3F8FF);
            jumpBox.CaretBrush = Ui.Brush(0xFF7CD8FF);
            jumpBox.SelectionBrush = Ui.Brush(0x667CD8FF);
            jumpBox.FontFamily = Ui.Font;
            jumpBox.FontSize = 13;
            jumpBox.TextAlignment = TextAlignment.Center;
            jumpBox.VerticalContentAlignment = VerticalAlignment.Center;
            jumpBox.Padding = new Thickness(0);
            jumpBox.ToolTip = "隐藏序号按填写顺序 1、2、3…，输入 1 ~ N 后按 Enter 或点「进入网址」跳转";
            jumpBox.PreviewTextInput += delegate(object s, TextCompositionEventArgs e)
            {
                foreach (char c in e.Text)
                {
                    if (!char.IsDigit(c))
                    {
                        e.Handled = true;
                        break;
                    }
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(jumpBox, "网址序号");
            boxFrame.Child = jumpBox;
            jumpInput.Children.Add(boxFrame);

            TextBlock after = Ui.Txt("条", 11, 0xB9C6D9EC, false);
            after.VerticalAlignment = VerticalAlignment.Center;
            after.Margin = new Thickness(5, 0, 0, 0);
            jumpInput.Children.Add(after);
            Grid.SetColumn(jumpInput, 1);

            Button go = Ui.SmallButton("进入网址", true, OnGo);
            go.Width = 84;
            go.Margin = new Thickness(8, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(go, "进入网址");
            Grid.SetColumn(go, 2);

            Button next = Ui.SmallButton("下一个网址", false, OnNext);
            next.Width = 92;
            next.Margin = new Thickness(8, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(next, "下一个网址");
            Grid.SetColumn(next, 3);

            navRow.Children.Add(prev);
            navRow.Children.Add(jumpInput);
            navRow.Children.Add(go);
            navRow.Children.Add(next);
            navContent.Children.Add(navRow);
            nav.Child = navContent;
            body.Children.Add(nav);

            Border statusBox = new Border();
            statusBox.CornerRadius = new CornerRadius(10);
            statusBox.Background = Ui.Brush(0x18FFFFFF);
            statusBox.BorderBrush = Ui.Brush(0x20FFFFFF);
            statusBox.BorderThickness = new Thickness(1);
            statusBox.Padding = new Thickness(12, 9, 12, 9);
            statusBox.Margin = new Thickness(0, 2, 0, 0);
            StackPanel statusRow = new StackPanel();
            statusRow.Orientation = Orientation.Horizontal;
            Border statusDot = new Border();
            statusDot.Width = 6;
            statusDot.Height = 6;
            statusDot.CornerRadius = new CornerRadius(3);
            statusDot.Background = Ui.Brush(0xFF7CD8FF);
            statusDot.VerticalAlignment = VerticalAlignment.Center;
            statusDot.Margin = new Thickness(0, 0, 8, 0);
            statusRow.Children.Add(statusDot);
            status = Ui.Txt("", 10.5, 0xCBDCEEF5, false);
            status.VerticalAlignment = VerticalAlignment.Center;
            statusRow.Children.Add(status);
            statusBox.Child = statusRow;
            body.Children.Add(statusBox);

            fileInfo = Ui.Txt("", 9.5, 0x849CB8CE, false);
            fileInfo.Margin = new Thickness(2, 10, 0, 0);
            body.Children.Add(fileInfo);

            TextBlock keys = Ui.Txt("F2 填充   ·   Enter 打开   ·   ← 上一个   ·   → 下一个   ·   Ctrl+G 跳号（输入框内 Enter 跳转）   ·   Esc 退出", 9.5, 0x7E97B3CC, false);
            keys.Margin = new Thickness(2, 4, 0, 0);
            body.Children.Add(keys);

            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Content = body;
            Grid.SetRow(scroll, 2);

            ResizeGrip grip = new ResizeGrip();
            grip.Width = 18;
            grip.Height = 18;
            grip.HorizontalAlignment = HorizontalAlignment.Right;
            grip.VerticalAlignment = VerticalAlignment.Bottom;
            grip.Opacity = 0.65;
            grip.Foreground = Ui.Brush(0x99FFFFFF);
            Grid.SetRow(grip, 2);
            StateChanged += delegate(object s, EventArgs e)
            {
                grip.Visibility = WindowState == WindowState.Maximized ? Visibility.Collapsed : Visibility.Visible;
            };

            layout.Children.Add(titleBar);
            layout.Children.Add(topLine);
            layout.Children.Add(scroll);
            layout.Children.Add(grip);
            root.Children.Add(shell);
            return root;
        }

        private void Reload()
        {
            urls.Clear();
            try
            {
                List<string> parsed = UrlList.Parse(UrlList.Read(filePath));
                urls.AddRange(parsed);
            }
            catch (Exception ex)
            {
                SetStatus("读取列表失败：" + ex.Message);
            }
            index = UrlState.Resolve(urls);
            Refresh();
            if (urls.Count > 0)
            {
                string resume = index > 0 ? "，已恢复到上次第 " + (index + 1) + " 条" : "";
                SetStatus("已载入 " + urls.Count + " 条网址（保持填写顺序）" + resume + "，点击「打开网址」开始。");
            }
            else
            {
                SetStatus("列表为空，请先点击「填充网址」。");
            }
        }

        private void Refresh()
        {
            if (urls.Count == 0)
            {
                counter.Text = "0 / 0";
                currentUrl.Text = "暂无网址";
                hint.Text = "点击「填充网址」，在内置记事本中每行输入一个网址并保存。";
            }
            else
            {
                if (index >= urls.Count)
                {
                    index = 0;
                }
                counter.Text = "第 " + (index + 1) + " / " + urls.Count + " 条";
                currentUrl.Text = urls[index];
                hint.Text = "按记事本填写顺序隐含编号，上一条 / 下一条依次循环，或输入序号跳转；退出后会记住当前位置。";
            }
            if (jumpBox != null)
            {
                jumpBox.Text = urls.Count == 0 ? "" : (index + 1).ToString();
            }
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string shownPath = filePath.StartsWith(appData, StringComparison.OrdinalIgnoreCase)
                ? filePath.Replace(appData, "%APPDATA%")
                : filePath;
            fileInfo.Text = "列表文件  " + shownPath + "   ·   共 " + urls.Count + " 条有效网址";
            SavePosition();
        }

        private void SavePosition()
        {
            string url = urls.Count > 0 && index >= 0 && index < urls.Count ? urls[index] : "";
            UrlState.Save(index < 0 ? 0 : index, url);
        }

        private void SetStatus(string message)
        {
            if (status != null)
            {
                status.Text = message;
            }
        }

        private void OnFill(object sender, RoutedEventArgs e)
        {
            NoteWindow note = new NoteWindow(UrlList.Read(filePath), filePath);
            note.Owner = this;
            bool? saved = note.ShowDialog();
            if (saved == true)
            {
                Reload();
                SetStatus("已保存 " + urls.Count + " 条网址，保持填写顺序；当前第 " + (urls.Count > 0 ? (index + 1).ToString() : "0") + " 条。");
            }
            else
            {
                SetStatus("已取消编辑，网址列表保持原样。");
            }
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            try
            {
                UrlList.Write(filePath, "");
                urls.Clear();
                index = 0;
                Refresh();
                SetStatus("已清空全部网址，列表文件已置空；点「填充网址」可重新输入。");
            }
            catch (Exception ex)
            {
                SetStatus("清空失败：" + ex.Message);
            }
        }

        private void OnOpen(object sender, RoutedEventArgs e)
        {
            if (urls.Count == 0)
            {
                SetStatus("列表为空，请先点击「填充网址」。");
                return;
            }
            Launch(urls[index], index + 1);
        }

        private void OnNext(object sender, RoutedEventArgs e)
        {
            if (urls.Count == 0)
            {
                SetStatus("列表为空，请先点击「填充网址」。");
                return;
            }
            index = (index + 1) % urls.Count;
            Refresh();
            Launch(urls[index], index + 1);
        }

        private void OnPrev(object sender, RoutedEventArgs e)
        {
            if (urls.Count == 0)
            {
                SetStatus("列表为空，请先点击「填充网址」。");
                return;
            }
            index = (index - 1 + urls.Count) % urls.Count;
            Refresh();
            Launch(urls[index], index + 1);
        }

        private void OnGo(object sender, RoutedEventArgs e)
        {
            if (urls.Count == 0)
            {
                SetStatus("列表为空，请先点击「填充网址」。");
                return;
            }
            int number;
            if (!int.TryParse(jumpBox.Text.Trim(), out number) || number < 1 || number > urls.Count)
            {
                SetStatus("请输入 1 ~ " + urls.Count + " 之间的序号，再点「进入网址」。");
                jumpBox.Focus();
                jumpBox.SelectAll();
                return;
            }
            index = number - 1;
            Refresh();
            Launch(urls[index], index + 1);
        }

        private void Launch(string url, int number)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(url);
                info.UseShellExecute = true;
                Process.Start(info);
                SetStatus("已打开第 " + number + " 条：" + url);
            }
            catch (Exception ex)
            {
                SetStatus("打开失败：" + ex.Message);
            }
        }

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool typing = jumpBox != null && jumpBox.IsKeyboardFocusWithin;
            if (e.Key == Key.F2 || (ctrl && e.Key == Key.E))
            {
                OnFill(this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.G)
            {
                jumpBox.Focus();
                jumpBox.SelectAll();
                SetStatus("输入 1 ~ " + urls.Count + " 的序号，按 Enter 或点「进入网址」跳转并打开。");
                e.Handled = true;
            }
            else if (e.Key == Key.Enter || (ctrl && e.Key == Key.O))
            {
                if (typing && !ctrl)
                {
                    OnGo(this, new RoutedEventArgs());
                }
                else
                {
                    OnOpen(this, new RoutedEventArgs());
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Right || (ctrl && e.Key == Key.N))
            {
                if (!typing || ctrl)
                {
                    OnNext(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Left || (ctrl && e.Key == Key.P))
            {
                if (!typing || ctrl)
                {
                    OnPrev(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }
    }

    // 软件内部记事本：多行编辑网址，保存并退出后主窗口重新载入列表。
    internal sealed class NoteWindow : Window
    {
        private readonly string filePath;
        private TextBox editor;
        private TextBlock placeholder;
        private TextBlock countInfo;
        private TextBlock errorInfo;
        private Grid rootGrid;
        private Border shellBorder;
        private Button maxButton;

        public NoteWindow(string text, string path)
        {
            filePath = path;
            Title = "内置记事本 - 网址列表";
            Width = 620;
            Height = 566;
            MinWidth = 460;
            MinHeight = 380;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = Ui.Font;
            Icon = AppIcon.Get();
            Glass.Enable(this);

            Content = BuildUi(text);
            WindowSizer.Enable(this, rootGrid, shellBorder, maxButton, 24, 18, 30);
            PreviewKeyDown += OnShortcut;
            editor.Focus();
            editor.CaretIndex = editor.Text.Length;
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private UIElement BuildUi(string text)
        {
            rootGrid = new Grid();
            rootGrid.Margin = new Thickness(24);
            rootGrid.Background = Brushes.Transparent;
            Grid root = rootGrid;
            shellBorder = Ui.Shell();
            Border shell = shellBorder;
            shell.Background = Ui.Gradient(0xF21B2A40, 0xEC0A1120); // 编辑窗口更实，避免后方主窗口文字透出
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.Child = layout;

            Grid titleBar = new Grid();
            titleBar.Background = Ui.Brush(0x12FFFFFF);
            titleBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    ToggleMaximize();
                    return;
                }
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };
            StackPanel titles = new StackPanel();
            titles.VerticalAlignment = VerticalAlignment.Center;
            titles.Margin = new Thickness(20, 0, 0, 0);
            titles.Children.Add(Ui.Txt("内置记事本", 14, 0xFFF4F9FF, true));
            TextBlock sub = Ui.Txt("每行一个网址 · 混乱文本点「排序」按原文顺序纵向提取 · # 注释忽略 · 可不写 https://", 9.5, 0x93AECBE6, false);
            sub.Margin = new Thickness(0, 1, 0, 0);
            titles.Children.Add(sub);
            titleBar.Children.Add(titles);

            StackPanel chrome = new StackPanel();
            chrome.Orientation = Orientation.Horizontal;
            chrome.HorizontalAlignment = HorizontalAlignment.Right;
            chrome.VerticalAlignment = VerticalAlignment.Center;
            chrome.Margin = new Thickness(0, 0, 12, 0);
            chrome.Children.Add(Ui.ChromeButton("—", false, delegate(object s, RoutedEventArgs e) { WindowState = WindowState.Minimized; }));
            maxButton = Ui.ChromeButton("□", false, delegate(object s, RoutedEventArgs e) { ToggleMaximize(); });
            maxButton.Margin = new Thickness(6, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(maxButton, "最大化");
            chrome.Children.Add(maxButton);
            Button close = Ui.ChromeButton("×", false, delegate(object s, RoutedEventArgs e) { Cancel(); });
            close.Margin = new Thickness(6, 0, 0, 0);
            chrome.Children.Add(close);
            titleBar.Children.Add(chrome);
            Grid.SetRow(titleBar, 0);

            Border topLine = Ui.TopLine();
            Grid.SetRow(topLine, 1);

            Grid body = new Grid();
            body.Margin = new Thickness(20, 16, 20, 12);
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(body, 2);

            Border editorFrame = new Border();
            editorFrame.CornerRadius = new CornerRadius(12);
            editorFrame.BorderThickness = new Thickness(1);
            editorFrame.BorderBrush = Ui.Brush(0x33FFFFFF);
            editorFrame.Background = Ui.Brush(0x800B1424);

            Grid editorGrid = new Grid();
            editor = new TextBox();
            editor.Text = text;
            editor.AcceptsReturn = true;
            editor.TextWrapping = TextWrapping.Wrap;
            editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            editor.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            editor.Background = Brushes.Transparent;
            editor.BorderThickness = new Thickness(0);
            editor.Foreground = Ui.Brush(0xFFEAF3FF);
            editor.CaretBrush = Ui.Brush(0xFF7CD8FF);
            editor.SelectionBrush = Ui.Brush(0x667CD8FF);
            editor.FontFamily = new FontFamily("Consolas, Microsoft YaHei UI");
            editor.FontSize = 13.5;
            editor.Padding = new Thickness(14);
            editor.TextChanged += delegate(object s, TextChangedEventArgs e) { UpdateCount(); };
            editorGrid.Children.Add(editor);

            placeholder = Ui.Txt("在此输入网址，一行一个…", 13, 0x7396B4CE, false);
            placeholder.Margin = new Thickness(15, 15, 0, 0);
            placeholder.IsHitTestVisible = false;
            editorGrid.Children.Add(placeholder);
            editorFrame.Child = editorGrid;
            Grid.SetRow(editorFrame, 0);

            countInfo = Ui.Txt("", 10.5, 0xA8C1DCEF, false);
            countInfo.Margin = new Thickness(2, 10, 0, 0);
            Grid.SetRow(countInfo, 1);
            body.Children.Add(editorFrame);
            body.Children.Add(countInfo);

            Border footer = new Border();
            footer.Background = Ui.Brush(0x10FFFFFF);
            footer.Padding = new Thickness(20, 12, 20, 14);
            Grid.SetRow(footer, 3);
            Grid footerGrid = new Grid();
            errorInfo = Ui.Txt("", 10.5, 0xFFFF9A9A, false);
            errorInfo.VerticalAlignment = VerticalAlignment.Center;
            footerGrid.Children.Add(errorInfo);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            Button sortButton = Ui.SmallButton("排序", false, delegate(object s, RoutedEventArgs e) { SortUrls(); });
            sortButton.ToolTip = "从混乱文本中提取网址，按出现顺序纵向排列";
            System.Windows.Automation.AutomationProperties.SetName(sortButton, "排序");
            buttons.Children.Add(sortButton);
            Button cancel = Ui.SmallButton("取消", false, delegate(object s, RoutedEventArgs e) { Cancel(); });
            cancel.Margin = new Thickness(10, 0, 0, 0);
            buttons.Children.Add(cancel);
            Button save = Ui.SmallButton("保存并退出", true, delegate(object s, RoutedEventArgs e) { Save(); });
            save.Margin = new Thickness(10, 0, 0, 0);
            buttons.Children.Add(save);
            footerGrid.Children.Add(buttons);
            footer.Child = footerGrid;

            ResizeGrip grip = new ResizeGrip();
            grip.Width = 18;
            grip.Height = 18;
            grip.HorizontalAlignment = HorizontalAlignment.Right;
            grip.VerticalAlignment = VerticalAlignment.Bottom;
            grip.Margin = new Thickness(0, 0, 2, 2);
            grip.Opacity = 0.65;
            grip.Foreground = Ui.Brush(0x99FFFFFF);
            Grid.SetRow(grip, 0);
            Grid.SetRowSpan(grip, 4);
            StateChanged += delegate(object s, EventArgs e)
            {
                grip.Visibility = WindowState == WindowState.Maximized ? Visibility.Collapsed : Visibility.Visible;
            };

            layout.Children.Add(titleBar);
            layout.Children.Add(topLine);
            layout.Children.Add(body);
            layout.Children.Add(footer);
            layout.Children.Add(grip);
            root.Children.Add(shell);
            UpdateCount();
            return root;
        }

        private void SortUrls()
        {
            List<string> found = UrlList.Extract(editor.Text);
            if (found.Count == 0)
            {
                errorInfo.Text = "没有识别到网址，请先粘贴含网址的文本。";
                return;
            }
            editor.Text = string.Join("\n", found.ToArray());
            editor.CaretIndex = editor.Text.Length;
            errorInfo.Text = "";
            UpdateCount();
            countInfo.Text += "   ·   已按原文顺序纵向排列";
            editor.Focus();
        }

        private void UpdateCount()
        {
            List<string> parsed = UrlList.Parse(editor.Text);
            countInfo.Text = "有效网址 " + parsed.Count + " 条   ·   按填写顺序隐含编号，保存后从第 1 条开始   ·   Ctrl+S 保存，Esc 取消";
            placeholder.Visibility = editor.Text.Trim().Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Save()
        {
            try
            {
                UrlList.Write(filePath, editor.Text);
                errorInfo.Text = "";
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                errorInfo.Text = "保存失败：" + ex.Message;
            }
        }

        private void Cancel()
        {
            DialogResult = false;
            Close();
        }

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            if (ctrl && e.Key == Key.S)
            {
                Save();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Cancel();
                e.Handled = true;
            }
        }
    }

    internal sealed class Program
    {
        [STAThread]
        private static void Main()
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.Run(new MainWindow());
        }
    }
}
