using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>An app in the Open app list: what it opens, and where its icon comes from.</summary>
    internal sealed record AppEntry(string Name, string? Aumid, string Exe, string Args, RandomAccessStreamGetter? Logo)
    {
        public AppTarget Target(string front) =>
            new(Aumid is not null ? AppTarget.AppsFolder + Aumid : Exe, Aumid is null ? Exe : "", Args, front, Name);

        public string Key => (Aumid ?? Exe).ToLowerInvariant();
    }

    internal delegate global::Windows.Storage.Streams.IRandomAccessStreamReference? RandomAccessStreamGetter();

    /// <summary>
    /// The apps on this PC, as the Start menu lists them: the Store apps of this user, and the programs the Start menu's
    /// shortcuts point at. Read once, on a background thread (a second or two), then kept.
    /// </summary>
    internal static class AppList
    {
        private static Task<List<AppEntry>>? s_all;

        public static Task<List<AppEntry>> All() => s_all ??= Task.Run(Read);

        private static List<AppEntry> Read()
        {
            var found = new Dictionary<string, AppEntry>();
            try
            {
                var pm = new global::Windows.Management.Deployment.PackageManager();
                foreach (var p in pm.FindPackagesForUser(""))
                {
                    if (p.IsFramework || p.IsResourcePackage)
                        continue;
                    IReadOnlyList<global::Windows.ApplicationModel.Core.AppListEntry> entries;
                    try
                    {
                        entries = p.GetAppListEntries();
                    }
                    catch
                    {
                        continue;
                    }
                    foreach (var e in entries)
                    {
                        string name = e.DisplayInfo.DisplayName;
                        if (name.Length == 0 || name.StartsWith("ms-resource:"))
                            continue;
                        var info = e.DisplayInfo;
                        var a = new AppEntry(name, e.AppUserModelId, "", "", () => info.GetLogo(new global::Windows.Foundation.Size(64, 64)));
                        found.TryAdd(a.Key, a);
                    }
                }
            }
            catch
            {
                // no Store apps listed: the programs still are
            }
            foreach (string dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), Environment.GetFolderPath(Environment.SpecialFolder.StartMenu) })
            {
                if (!Directory.Exists(dir))
                    continue;
                foreach (string lnk in Directory.EnumerateFiles(dir, "*.lnk", new EnumerationOptions
                {
                    // the old names Windows keeps as locked links (Programs in other languages): skipped, not a failure
                    RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
                }))
                {
                    var (exe, args) = Shortcut(lnk);
                    string name = Path.GetFileNameWithoutExtension(lnk);
                    if (exe is null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe) || IsExplorer(exe)
                        || Regex.IsMatch(name + " " + Path.GetFileName(exe), "unins|uninstall|setup|readme|help", RegexOptions.IgnoreCase))
                        continue;
                    found.TryAdd(exe.ToLowerInvariant(), new AppEntry(name, null, exe, args, null));
                }
            }
            return found.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // shortcuts to Explorer open a folder: not Explorer itself, which comes as File Explorer
        private static bool IsExplorer(string exe) => Path.GetFileName(exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

        /// <summary>A program's name: its description, else its product, else the file's name.</summary>
        public static string NameOf(string exe)
        {
            if (IsExplorer(exe))
                return "File Explorer";
            var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            return v.FileDescription is { Length: > 1 } d ? d : v.ProductName is { Length: > 1 } n ? n : Path.GetFileNameWithoutExtension(exe);
        }

        /// <summary>The apps with a window now, front first, each once; those not in the list made from their program.</summary>
        public static List<AppEntry> OpenNow(List<AppEntry> all)
        {
            var byKey = all.GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.First());
            var seen = new HashSet<string>();
            var open = new List<AppEntry>();
            string me = Path.GetFileName(Environment.ProcessPath ?? "").ToLowerInvariant();
            foreach (IntPtr w in Launcher.AppWindows())
            {
                string? app = Launcher.AppOf(w)?.ToLowerInvariant();
                if (app is null || Path.GetFileName(app) == me || !seen.Add(app))   // CuttingBoard itself, wherever it runs from
                    continue;
                if (byKey.TryGetValue(app, out AppEntry? a))
                    open.Add(a);
                else if (app.EndsWith(".exe") && File.Exists(app))
                    open.Add(new AppEntry(NameOf(app), null, Launcher.AppOf(w)!, "", null));
            }
            return open;
        }

        // apps a gesture often opens, in this order (user 2026-12-18: not only the apps open now): a Store app by its
        // package's family name (the id before '!'), a program by its file's name. Browsers come right after Calculator.
        private static readonly string[] SuggestedFirst = { "Microsoft.WindowsCalculator_8wekyb3d8bbwe" };
        private static readonly string[] Browsers =
        {
            "msedge.exe", "chrome.exe", "firefox.exe", "brave.exe", "vivaldi.exe", "opera.exe", "zen.exe",
            "TheBrowserCompany.Arc_ttt1ap7aakyb4",
        };
        private static readonly string[] SuggestedThen =
        {
            "Microsoft.WindowsNotepad_8wekyb3d8bbwe", "notepad.exe", "Microsoft.WindowsTerminal_8wekyb3d8bbwe",
            "Microsoft.ScreenSketch_8wekyb3d8bbwe", "windows.immersivecontrolpanel_cw5n1h2txyewy", "Taskmgr.exe",
            "Microsoft.Windows.Photos_8wekyb3d8bbwe", "Code.exe", "Spotify.exe", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0",
        };

        /// <summary>The suggested apps that are on this PC: Calculator, the browsers (the default one first), then a few
        /// Windows apps everyone has.</summary>
        public static List<AppEntry> Suggested(List<AppEntry> all)
        {
            static string Id(AppEntry a) => a.Aumid is { } id ? id.Split('!')[0] : Path.GetFileName(a.Exe);
            AppEntry? Find(string id) => all.FirstOrDefault(a => Id(a).Equals(id, StringComparison.OrdinalIgnoreCase));
            var list = new List<AppEntry>();
            void Add(AppEntry? a)
            {
                if (a is not null && !list.Contains(a))
                    list.Add(a);
            }
            foreach (string id in SuggestedFirst)
                Add(Find(id));
            if (DefaultBrowser() is { } exe)
                Add(all.FirstOrDefault(a => a.Aumid is null && a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))
                    ?? Find(Path.GetFileName(exe)));
            foreach (string id in Browsers)
                Add(Find(id));
            // Opera's shortcut opens its launcher.exe: known by its name
            if (!list.Any(a => a.Name.StartsWith("Opera", StringComparison.OrdinalIgnoreCase)))
                Add(all.FirstOrDefault(a => a.Aumid is null && a.Name.StartsWith("Opera", StringComparison.OrdinalIgnoreCase)));
            foreach (string id in SuggestedThen)
                Add(Find(id));
            return list;
        }

        /// <summary>The program that opens https links (Windows' default browser), or null.</summary>
        private static string? DefaultBrowser()
        {
            try
            {
                using var choice = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
                if (choice?.GetValue("ProgId") is not string progId)
                    return null;
                using var cmd = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
                if (cmd?.GetValue(null) is not string line)
                    return null;
                Match m = Regex.Match(line, "^\\s*\"([^\"]+)\"|^\\s*(\\S+\\.exe)", RegexOptions.IgnoreCase);
                string exe = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                return exe.Length > 0 ? Environment.ExpandEnvironmentVariables(exe) : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The app's icon, 20 px: the Store app's logo, else the program's own.</summary>
        public static FrameworkElement Icon(AppEntry a) => Shown(20, a.Key, () => Load(a.Logo, a.Exe));

        /// <summary>The icon of what a target opens.</summary>
        public static FrameworkElement Icon(AppTarget t)
        {
            if (!t.IsApp)
                return Lucide.Icon(t.Launch.Contains("://") ? "link" : "external-link", 16, "text");
            return Shown(16, KeyOf(t), () => LoadFor(t));
        }

        /// <summary>A profile's app's icon (its id: a Store app's, or a program), or null: no app, or no icon to be had.</summary>
        public static Task<ImageSource?> IconOf(string id) => id.Length == 0 ? Task.FromResult<ImageSource?>(null)
            : Kept(id.ToLowerInvariant(), async () =>
            {
                if (id.Contains('!'))
                    return await LoadFor(new AppTarget(AppTarget.AppsFolder + id, "", "", "", ""));
                string? exe = await Task.Run(() => Find(id));
                return exe is null ? null : await Load(null, exe);
            });

        /// <summary>A program by its path; by its file's name alone (League: its folder isn't kept) where Riot puts it.</summary>
        private static string? Find(string exe)
        {
            if (Path.IsPathRooted(exe))
                return File.Exists(exe) ? exe : null;
            return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .SelectMany(d => new[] { "", "Games", "Program Files", "Program Files (x86)" }.Select(f => Path.Combine(d.Name, f, "Riot Games", "League of Legends", "Game", exe)))
                .FirstOrDefault(File.Exists);
        }

        private static string KeyOf(AppTarget t) => (t.Aumid ?? t.Exe).ToLowerInvariant();

        // each app's icon is read once, then kept: shown again it is there at once, not after an empty moment (user
        // 2026-12-14). UI thread only, as the pictures are.
        private static readonly Dictionary<string, Task<ImageSource?>> s_icons = new();

        private static Task<ImageSource?> Kept(string key, Func<Task<ImageSource?>> load) =>
            s_icons.TryGetValue(key, out var t) && !(t.IsCompleted && t.Result is null) ? t : s_icons[key] = Safe(load);

        private static async Task<ImageSource?> Safe(Func<Task<ImageSource?>> load)
        {
            try
            {
                return await load();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>An icon's place, never empty: the icon when it is kept; else a pulsing grey until it is read, then the
        /// icon fades in. An app without one gets a window.</summary>
        private static Grid Shown(double size, string key, Func<Task<ImageSource?>> load)
        {
            var g = new Grid { Width = size, Height = size };
            FrameworkElement Made(ImageSource? src) => src is null ? Lucide.Icon("app-window", size, "dim")
                : new Image { Width = size, Height = size, Stretch = Stretch.Uniform, Source = src };
            var t = Kept(key, load);
            if (t.IsCompleted)
            {
                g.Children.Add(Made(t.Result));
                return g;
            }
            g.Children.Add(Ui.Skeleton(size, size, 5));
            async void Wait()
            {
                var e = new Grid { Children = { Made(await t) } };   // faded as a box: a font icon has a transform of its own, which a fade may not share
                e.Opacity = 0;
                e.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) };
                g.Children.Clear();
                g.Children.Add(e);
                g.DispatcherQueue.TryEnqueue(() => e.Opacity = 1);
            }
            Wait();
            return g;
        }

        /// <summary>Reads the icons the Gestures page will show, as the app starts, so they are there when it opens; then the
        /// list of apps and their icons, those open now first, one at a time, so the lists open full.</summary>
        public static async void Preload()
        {
            var details = Settings.Gestures.Where(g => g.Action == "Open app").Select(g => g.Shortcut).ToList();
            if (Settings.Get(Settings.FirmPressAction, "") == "Open app")
                details.Add(Settings.Get(Settings.FirmPressShortcut, ""));
            foreach (string d in details)
                if (AppTarget.Parse(d) is { IsApp: true } t)
                    _ = Kept(KeyOf(t), () => LoadFor(t));
            _ = Kept(KeyOf(AppTarget.Calculator), () => LoadFor(AppTarget.Calculator));
            try
            {
                var all = await All();
                foreach (AppEntry a in (await Task.Run(() => OpenNow(all))).Concat(all))
                {
                    if (!s_icons.ContainsKey(a.Key))
                    {
                        await Kept(a.Key, () => Load(a.Logo, a.Exe));
                        await Task.Delay(5);   // the app stays quick meanwhile
                    }
                }
            }
            catch
            {
                // read when they are shown
            }
        }

        private static async Task<ImageSource?> LoadFor(AppTarget t)
        {
            if (t.Aumid is not { } id)
                return await Load(null, t.Exe);
            return await Load(await Task.Run(() => LogoOf(id)) ?? (await All()).FirstOrDefault(x => string.Equals(x.Aumid, id, StringComparison.OrdinalIgnoreCase))?.Logo, "");
        }

        /// <summary>A Store app's logo straight from its package (the id starts with the package's family name); the whole list takes a second or two.</summary>
        private static RandomAccessStreamGetter? LogoOf(string id)
        {
            try
            {
                int bang = id.IndexOf('!');
                if (bang > 0)
                    foreach (var p in new global::Windows.Management.Deployment.PackageManager().FindPackagesForUser("", id[..bang]))
                        foreach (var e in p.GetAppListEntries())
                            if (string.Equals(e.AppUserModelId, id, StringComparison.OrdinalIgnoreCase))
                            {
                                var info = e.DisplayInfo;
                                return () => info.GetLogo(new global::Windows.Foundation.Size(64, 64));
                            }
            }
            catch
            {
                // looked up in the list instead
            }
            return null;
        }

        private static async Task<ImageSource?> Load(RandomAccessStreamGetter? logo, string exe)
        {
            try
            {
                global::Windows.Storage.Streams.IRandomAccessStream? s = null;
                if (logo?.Invoke() is { } r)
                {
                    // a Store app's logo sits in a lot of empty space: shown without it, as big as a program's icon
                    if (await Trimmed(await r.OpenReadAsync()) is { } trimmed)
                    {
                        var src = new SoftwareBitmapSource();
                        await src.SetBitmapAsync(trimmed);
                        return src;
                    }
                    s = await r.OpenReadAsync();
                }
                else if (exe.Length > 0)
                {
                    var f = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(exe);
                    // Windows' thumbnails can fail the first time they are asked (a COMException, about one start in two): again
                    for (int go = 0; go < 5 && s is not { Size: > 0 }; go++)
                    {
                        if (go > 0)
                            await Task.Delay(100 * go);
                        try
                        {
                            s = await f.GetThumbnailAsync(global::Windows.Storage.FileProperties.ThumbnailMode.SingleItem, 32);
                        }
                        catch (COMException)
                        {
                        }
                    }
                }
                if (s is null)
                    return null;
                var b = new BitmapImage();
                await b.SetSourceAsync(s);
                return b;
            }
            catch
            {
                return null;   // no icon: the name still says it
            }
        }

        /// <summary>The picture cut to what is drawn in it (alpha over 24), square, as premultiplied BGRA; null if it can't be read.</summary>
        private static async Task<global::Windows.Graphics.Imaging.SoftwareBitmap?> Trimmed(global::Windows.Storage.Streams.IRandomAccessStream s)
        {
            try
            {
                var dec = await global::Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(s);
                var pf = global::Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8;
                var am = global::Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied;
                var px = (await dec.GetPixelDataAsync(pf, am, new global::Windows.Graphics.Imaging.BitmapTransform(),
                    global::Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation, global::Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage)).DetachPixelData();
                int w = (int)dec.PixelWidth, h = (int)dec.PixelHeight, x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] > 24)
                            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
                if (x1 < 0)
                    return null;
                int side = Math.Max(x1 - x0, y1 - y0) + 1, cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
                int left = Math.Clamp(cx - side / 2, 0, Math.Max(0, w - side)), top = Math.Clamp(cy - side / 2, 0, Math.Max(0, h - side));
                side = Math.Min(side, Math.Min(w, h));
                var t = new global::Windows.Graphics.Imaging.BitmapTransform { Bounds = new global::Windows.Graphics.Imaging.BitmapBounds { X = (uint)left, Y = (uint)top, Width = (uint)side, Height = (uint)side } };
                return await dec.GetSoftwareBitmapAsync(pf, am, t, global::Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation, global::Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
            }
            catch
            {
                return null;
            }
        }

        // ---------------------------------------------------------------- .lnk

        private static (string? Exe, string Args) Shortcut(string lnk)
        {
            try
            {
                var link = (IShellLinkW)new ShellLink();
                ((IPersistFile)link).Load(lnk, 0);
                var path = new char[1024];
                link.GetPath(path, path.Length, IntPtr.Zero, 0);
                var args = new char[2048];
                link.GetArguments(args, args.Length);
                string exe = new string(path).TrimEnd('\0');
                return (exe.Length > 0 ? Environment.ExpandEnvironmentVariables(exe) : null, new string(args).TrimEnd('\0'));
            }
            catch
            {
                return (null, "");
            }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] file, int max, IntPtr data, uint flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] name, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] args, int max);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        }
    }

    /// <summary>
    /// The Open app panel (Vellum Gestures · Open app), in the middle of the app with the page dimmed: search, Browse…,
    /// the apps open now and all of them, then Arguments and If in front for an app. Every pick is kept as it is made.
    /// </summary>
    internal sealed class OpenAppPanel : Grid
    {
        private const double W = 520, ListH = 322;
        private readonly Action<AppTarget> _picked;
        private AppTarget? _target;
        private readonly StackPanel _rows = new();
        private readonly Grid _appRows = new();
        private readonly TextBox _search;
        private List<AppEntry> _all = new(), _open = new(), _suggested = new();
        private bool _shown;   // the picked one has been scrolled to
        private readonly ScrollViewer _scroll;

        public static void Show(FrameworkElement from, string gesture, AppTarget? now, Action<AppTarget> picked, Action? closed = null) =>
            TapBackPanel.ShowPanel(from, W, 598, f => new OpenAppPanel(f, gesture, now, picked), closed);

        /// <summary>The same list to pick a profile's app: no arguments, and a pick closes it.</summary>
        public static void ShowProfile(FrameworkElement from, bool game, Action<AppTarget> picked) =>
            TapBackPanel.ShowPanel(from, W, 48 + 44 + ListH + 16, f => new OpenAppPanel(f, "", null, t =>
            {
                if (!t.IsApp)
                    return;
                f.Hide();
                picked(t);
            }, profile: game ? "Start the game first: pick the game itself under Open now, not its launcher" : "The profile runs while this app is in front"));

        private OpenAppPanel(Flyout flyout, string gesture, AppTarget? now, Action<AppTarget> picked, string? profile = null)
        {
            Width = W;
            _target = now;
            _picked = picked;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(ListH + 16) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new Grid();
            var title = Ui.Text(profile is null ? "Open app" : "Choose an app", 15, bold: true);
            title.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(title);
            var sub = Ui.Text(profile ?? $"What {gesture} opens", 13, "dim");
            sub.VerticalAlignment = VerticalAlignment.Top;
            sub.Margin = new Thickness(0, 22, 100, 0);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            head.Children.Add(sub);
            var done = Ui.Button("Done", primary: true, width: 84);
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.VerticalAlignment = VerticalAlignment.Top;
            done.Click += (_, _) => flyout.Hide();
            head.Children.Add(done);
            Children.Add(head);

            var find = new Grid();
            find.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            find.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            _search = Ui.TextField("", double.NaN);
            _search.PlaceholderText = "Search apps, or paste a web address";
            _search.TextChanged += (_, _) => Fill();
            find.Children.Add(_search);
            var browse = Ui.Button("Browse", width: 100);
            browse.HorizontalAlignment = HorizontalAlignment.Right;
            browse.Click += async (_, _) => await Browse();
            Grid.SetColumn(browse, 1);
            find.Children.Add(browse);
            find.VerticalAlignment = VerticalAlignment.Top;
            Children.Add(Ui.At(find, 1));

            _scroll = Ui.StopAtEnds(new ScrollViewer { Content = _rows, Padding = new Thickness(0, 4, 0, 6) });
            var list = new Border
            {
                Height = ListH, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(10),
                Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1),
                Child = _scroll,
            };
            Children.Add(Ui.At(list, 2));
            if (profile is null)
                Children.Add(Ui.At(_appRows, 3));
            ShowLoading();
            ShowAppRows();
            _ = Load();
        }

        private async Task Load()
        {
            _all = await AppList.All();
            _open = await Task.Run(() => AppList.OpenNow(_all));
            // suggested: those not open now already (they are a line above)
            _suggested = AppList.Suggested(_all).Where(a => !_open.Any(o => o.Key == a.Key)).ToList();
            Fill();
        }

        private void ShowLoading()
        {
            _rows.Children.Add(Header("OPEN NOW"));
            for (int i = 0; i < 7; i++)
            {
                var r = Ui.SkeletonRow(i, 16, 20, 46);
                r.Height = 36;
                _rows.Children.Add(r);
            }
        }

        private static TextBlock Header(string text)
        {
            var t = Ui.Text(text, 11, "dim", bold: true);
            t.CharacterSpacing = 60;
            t.Margin = new Thickness(14, 12, 0, 6);
            return t;
        }

        private void Fill()
        {
            _rows.Children.Clear();
            string q = _search.Text.Trim();
            if (Address(q) is { } address)
            {
                _rows.Children.Add(Header("OPEN"));
                _rows.Children.Add(Row(Lucide.Icon(address.Contains("://") ? "link" : "external-link", 16, "text"), $"Open {q}",
                    _target is { IsApp: false } t && t.Launch == address, () => Pick(new AppTarget(address, "", "", "Blink", q))));
            }
            bool Fits(AppEntry a) => q.Length == 0 || a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase);
            void Section(string head, IEnumerable<AppEntry> apps)
            {
                var shown = apps.Where(Fits).ToList();
                if (shown.Count == 0)
                    return;
                _rows.Children.Add(Header(head));
                foreach (AppEntry a in shown)
                    _rows.Children.Add(Row(AppList.Icon(a), a.Name, Picked(a), () => Pick(a.Target(_target?.Front ?? "Blink") with
                    {
                        Args = Picked(a) && _target is not null ? _target.Args : a.Args,
                    })));
            }
            Section("OPEN NOW", _open);
            Section("SUGGESTED", _suggested);
            Section("ALL APPS", _all);
            if (!_shown && _all.Count > 0 && _rows.Children.OfType<FrameworkElement>().FirstOrDefault(e => e.Tag is true) is { } picked)
            {
                _shown = true;
                // once it has a place in the list: the list scrolls so it is a little above the middle
                void Placed(object? sender, object e)
                {
                    if (picked.ActualHeight <= 0 || _scroll.ViewportHeight <= 0)
                        return;
                    picked.LayoutUpdated -= Placed;
                    double y = picked.TransformToVisual(_rows).TransformPoint(default).Y;
                    _scroll.ChangeView(null, Math.Max(0, y - _scroll.ViewportHeight * 0.4), null, true);
                }
                picked.LayoutUpdated += Placed;
            }
            if (_rows.Children.Count == 0 && _all.Count == 0)
                ShowLoading();
            else if (_rows.Children.Count == 0)
            {
                var none = Ui.Text("Nothing found. Browse opens any program or file", 13, "dim");
                none.Margin = new Thickness(14, 14, 14, 0);
                _rows.Children.Add(none);
            }
        }

        private bool Picked(AppEntry a) => _target is { } t && t.IsApp
            && string.Equals(t.Aumid ?? t.Exe, a.Aumid ?? a.Exe, StringComparison.OrdinalIgnoreCase);

        /// <summary>A web address (with or without https://), or a file or folder that is there; else null.</summary>
        private static string? Address(string q)
        {
            if (q.Length == 0)
                return null;
            if (Regex.IsMatch(q, @"^[a-z][a-z0-9+.-]*://\S+$", RegexOptions.IgnoreCase))
                return q;
            if (Regex.IsMatch(q, @"^[\w-]+(\.[\w-]+)+(:\d+)?(/\S*)?$") && !File.Exists(q))
                return "https://" + q;
            string path = Environment.ExpandEnvironmentVariables(q.Trim('"'));
            return path.Contains('\\') && (File.Exists(path) || Directory.Exists(path)) ? path : null;
        }

        private FrameworkElement Row(FrameworkElement icon, string name, bool on, Action pick)
        {
            var g = new Grid { Height = 36, Margin = new Thickness(6, 0, 6, 0), Tag = on };
            var p = new Pressable(name) { CornerRadius = new CornerRadius(7), Fill = on ? "selection" : null, Hover = "selection" };
            p.Pressed += pick;
            g.Children.Add(p);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.Margin = new Thickness(10, 0, 0, 0);
            icon.IsHitTestVisible = false;
            g.Children.Add(icon);
            var t = Ui.Text(name, 13, semibold: on);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(40, 0, on ? 40 : 12, 0);
            g.Children.Add(t);
            if (on)
            {
                var check = Lucide.Icon("check", 16, "accent");
                check.HorizontalAlignment = HorizontalAlignment.Right;
                check.Margin = new Thickness(0, 0, 16, 0);
                check.IsHitTestVisible = false;
                g.Children.Add(check);
            }
            return g;
        }

        private void Pick(AppTarget t)
        {
            _target = t;
            _picked(t);
            Fill();
            ShowAppRows();
        }

        /// <summary>Arguments and If in front, for an app: a website or a file simply opens.</summary>
        private void ShowAppRows()
        {
            _appRows.Children.Clear();
            // always there, so the panel keeps its height and stays in the middle of the app; greyed out unless an app
            // is picked (a website or a file simply opens)
            AppTarget t = _target ?? new AppTarget("", "", "", "Blink", "");
            bool app = t.IsApp;
            var rows = new StackPanel();
            var args = Ui.TextField(t.Args, 394);
            args.FontFamily = (FontFamily)Application.Current.Resources["CbMonoFont"];
            args.FontSize = 12;
            args.PlaceholderText = "None: it just opens";
            ToolTipService.SetToolTip(args, "What the app starts with, as in PowerToys Workspaces: a folder, a file or --new-window");
            void Keep()
            {
                if (_target is { } now && now.Args != args.Text.Trim())
                    Pick(now with { Args = args.Text.Trim() });
            }
            args.LostFocus += (_, _) => Keep();
            args.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    Keep();
            };
            rows.Children.Add(Line("Arguments", args));
            bool another = t.Front == "New window";
            var open = Ui.Segmented(new[] { "Bring forward", "New window" }, another ? 1 : 0, i =>
            {
                if (_target is { } now)
                    Pick(now with { Front = i == 1 ? "New window" : "Blink" });
            }, 394);
            ToolTipService.SetToolTip(open, "Bring forward: the open window comes to the front (it starts if none is open). New window: always another (some apps have only one, as Calculator)");
            rows.Children.Add(Line("If open", open));
            string[] fronts = { "Blink", "Minimise" };   // Blink first: the default (user 2026-12-14)
            var front = Ui.Segmented(fronts, t.Front == "Minimise" ? 1 : 0, i =>
            {
                if (_target is { } now)
                {
                    _target = now with { Front = fronts[i] };
                    _picked(_target);
                }
            }, 394);
            ToolTipService.SetToolTip(front, "When the gesture runs and the app is already the one in front: it minimises, or its title bar blinks quickly (as when a window asks for attention)");
            if (another)
            {
                front.Opacity = 0.4;
                front.IsHitTestVisible = false;
            }
            rows.Children.Add(Line("If in front", front));
            if (!app)
            {
                rows.Opacity = 0.4;
                rows.IsHitTestVisible = false;
                ToolTipService.SetToolTip(_appRows, "For an app: a website or a file simply opens");
            }
            _appRows.Children.Add(rows);
        }

        private static Grid Line(string label, FrameworkElement control)
        {
            var g = new Grid { Height = 56 };
            g.Children.Add(new Border { Height = 1, Background = Ui.B("divider"), VerticalAlignment = VerticalAlignment.Top });
            g.Children.Add(Ui.Text(label, 14));
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(control);
            return g;
        }

        private async Task Browse()
        {
            var picker = new global::Windows.Storage.Pickers.FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, ShellWindow.Hwnd);
            picker.FileTypeFilter.Add("*");
            var f = await picker.PickSingleFileAsync();
            if (f is null)
                return;
            string path = f.Path;
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                Pick(new AppTarget(path, path, "", _target?.Front ?? "Blink", AppList.NameOf(path)));
            }
            else
                Pick(new AppTarget(path, "", "", "Blink", Path.GetFileName(path)));
            _search.Text = "";
        }
    }

    /// <summary>
    /// The Run command panel (Vellum Gestures · Run command): the command in a wide edit box, Show window, and Try it,
    /// which runs it once and says how it went. Kept as typed.
    /// </summary>
    internal sealed class CommandPanel : StackPanel
    {
        private const double W = 520;
        private CommandTarget _c;
        private readonly Action<CommandTarget> _changed;

        public static void Show(FrameworkElement from, string gesture, CommandTarget now, Action<CommandTarget> changed, Action? closed = null) =>
            TapBackPanel.ShowPanel(from, W, 248, f => new CommandPanel(f, gesture, now, changed), closed);

        private CommandPanel(Flyout flyout, string gesture, CommandTarget now, Action<CommandTarget> changed)
        {
            Width = W;
            _c = now;
            _changed = changed;
            var head = new Grid { Height = 52 };
            var title = Ui.Text("Run command", 15, bold: true);
            title.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(title);
            var sub = Ui.Text($"What {gesture} runs", 13, "dim");
            sub.VerticalAlignment = VerticalAlignment.Top;
            sub.Margin = new Thickness(0, 22, 100, 0);
            head.Children.Add(sub);
            var done = Ui.Button("Done", primary: true, width: 84);
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(done);
            Children.Add(head);

            var box = Ui.TextField(now.Command, W);
            box.Height = box.MinHeight = 68;
            box.TextWrapping = TextWrapping.Wrap;
            box.AcceptsReturn = false;
            box.Padding = new Thickness(12, 9, 12, 8);
            box.FontFamily = (FontFamily)Application.Current.Resources["CbMonoFont"];
            box.PlaceholderText = @"code C:\Dev";
            box.Margin = new Thickness(0, 0, 0, 16);
            box.TextChanged += (_, _) => Keep(_c with { Command = box.Text.Trim() });
            Children.Add(box);
            done.Click += (_, _) => flyout.Hide();
            flyout.Opened += (_, _) => box.Focus(FocusState.Programmatic);

            var show = Ui.Switch(now.Show, v => Keep(_c with { Show = v }));
            Children.Add(Line("Show window", "Off: it runs in the background", "dim", show, out _));
            var run = Ui.Button("Run once", icon: "play", width: 110);
            Children.Add(Line("Try it", "Runs it now, as the gesture would", "dim", run, out TextBlock said));
            run.Click += async (_, _) =>
            {
                run.IsEnabled = false;
                said.Text = "Running";
                said.Foreground = Ui.B("dim");
                var (ok, text) = await TryIt(_c);
                said.Text = text;
                said.Foreground = Ui.B(ok ? "good" : "loud");
                run.IsEnabled = true;
            };
        }

        private void Keep(CommandTarget c)
        {
            _c = c;
            _changed(c);
        }

        private static Grid Line(string label, string desc, string color, FrameworkElement control, out TextBlock said)
        {
            var g = new Grid { Height = 56 };
            g.Children.Add(new Border { Height = 1, Background = Ui.B("divider"), VerticalAlignment = VerticalAlignment.Top });
            var l = Ui.Text(label, 14);
            l.VerticalAlignment = VerticalAlignment.Top;
            l.Margin = new Thickness(0, 9, 0, 0);
            g.Children.Add(l);
            said = Ui.Text(desc, 12, color);
            said.VerticalAlignment = VerticalAlignment.Bottom;
            said.Margin = new Thickness(0, 0, 130, 9);
            said.TextTrimming = TextTrimming.CharacterEllipsis;
            g.Children.Add(said);
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(control);
            return g;
        }

        /// <summary>Runs it once: worked (and how long), the error, or still running after 10 s (fine for a server).</summary>
        private static Task<(bool, string)> TryIt(CommandTarget c) => Task.Run(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var p = Launcher.Run(c, out string? problem);
            if (p is null)
                return (false, problem ?? "It didn't start");
            if (c.Show)
                return (true, "Started in its window");
            var err = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(10_000))
                return (true, "Started, still running after 10 s");
            string e = err.Wait(500) ? err.Result.Trim().Split('\n')[0].Trim() : "";
            return p.ExitCode == 0
                ? (true, $"Worked, {clock.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)} s")
                : (false, e.Length > 0 ? e : $"Failed, code {p.ExitCode}");
        });
    }
}
