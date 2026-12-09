using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SpiritNest.Models;
using SpiritNest.Services;
using SpiritNest.ViewModels;

namespace SpiritNest.Views;

/// <summary>All pages stacked in the middle of the screen. Click launches like the notch.</summary>
public partial class PageBoardWindow : Window
{
    private int _columns = 6;

    private readonly LibraryStore _library;
    private readonly IconService _icons;
    private readonly ShellLaunchService _launch;
    private readonly SettingsStore _settings;
    private readonly Rect _work;
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private readonly List<string> _groupIds = [];
    private readonly List<Border> _groupRules = [];
    private readonly List<ItemVm> _items = [];
    private bool _placing;
    private bool _topPinned;
    private bool _userMoved;
    private double _pinnedTop;
    private bool _morphing;
    private bool _morphCollapse;
    private FrameworkElement? _morphSection;
    private UIElement? _morphHeader;
    private UIElement? _morphVerticalName;
    private double _morphFromH;
    private double _morphToH;
    private DateTime _morphStartUtc;

    private TimeSpan MorphDuration =>
        TimeSpan.FromMilliseconds(SnapAnimationMs(_settings.Current.AnimationDurationMs));

    public PageBoardWindow(
        LibraryStore library,
        IconService icons,
        ShellLaunchService launch,
        SettingsStore settings,
        Rect workArea,
        int iconsPerRow)
    {
        _library = library;
        _icons = icons;
        _launch = launch;
        _settings = settings;
        _work = workArea;
        _columns = Math.Clamp(iconsPerRow, AppSettings.IconsPerRowMin, AppSettings.IconsPerRowMax);
        InitializeComponent();
        ApplyWidth();
        Scroller.MaxHeight = Math.Max(120, _work.Height - 72);
        Build();
        SourceInitialized += (_, _) => Fit();
        Closed += (_, _) => StopMorph();
    }

    public void SetIconsPerRow(int iconsPerRow)
    {
        var columns = Math.Clamp(iconsPerRow, AppSettings.IconsPerRowMin, AppSettings.IconsPerRowMax);
        if (columns == _columns) return;
        _columns = columns;
        ApplyWidth();
        Reload();
    }

    private void ApplyWidth()
    {
        // 40 is window and icon padding. 24 is the vertical group name beside the icons.
        var wanted = 40 + 24 + _columns * 68d;
        var max = Math.Max(120, _work.Width - 32);
        Width = Math.Min(wanted, max);
    }

    public void Reload()
    {
        FinishMorph();
        Build();
        Dispatcher.BeginInvoke(() =>
        {
            ApplyWindowHeight();
            Fit();
        }, DispatcherPriority.Loaded);
    }

    public void RefreshRecycleIcons()
    {
        foreach (var vm in _items)
        {
            if (!ShellPlaces.IsRecycleBin(vm.Model)) continue;
            vm.LoadIcon(_icons);
        }
    }

    private void Build()
    {
        PageList.Children.Clear();
        _items.Clear();
        _groupIds.Clear();
        _groupRules.Clear();
        var pages = _library.Current.Categories
            .Where(c => c.Visible)
            .OrderBy(c => c.SortOrder)
            .ToList();
        for (var i = 0; i < pages.Count; i++)
        {
            if (i > 0)
            {
                var rule = GroupRule();
                _groupRules.Add(rule);
                PageList.Children.Add(rule);
            }
            _groupIds.Add(pages[i].Id);
            PageList.Children.Add(BuildPage(pages[i]));
        }
        SyncRules();
    }

    private UIElement BuildPage(CategoryInfo page)
    {
        var open = !_collapsed.Contains(page.Id);
        var name = string.IsNullOrWhiteSpace(page.Name) ? "未命名" : page.Name;
        var muted = new SolidColorBrush(Color.FromRgb(0xA8, 0xA0, 0x96));
        var chevronFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        var collapsedChevron = new TextBlock
        {
            Text = "\uE76C",
            FontFamily = chevronFont,
            FontSize = 10,
            Foreground = muted,
            VerticalAlignment = VerticalAlignment.Center,
            Width = 14
        };
        var collapsedTitle = new TextBlock
        {
            Text = name,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeService.Brush(ThemeService.GroupName),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0)
        };
        var collapsedHead = new StackPanel { Orientation = Orientation.Horizontal };
        collapsedHead.Children.Add(collapsedChevron);
        collapsedHead.Children.Add(collapsedTitle);
        var collapsedBar = new Button
        {
            Content = collapsedHead,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(4),
            Margin = new Thickness(0, 2, 0, 0),
            Visibility = open ? Visibility.Collapsed : Visibility.Visible,
            Style = (Style)FindResource("BoardChrome")
        };
        var expandedChevron = new TextBlock
        {
            Text = "\uE70D",
            FontFamily = chevronFont,
            FontSize = 10,
            Foreground = muted,
            Width = 14,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var expandedTitle = new TextBlock
        {
            Text = string.Join("\n", name.Where(c => c is not '\r' and not '\n')),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeService.Brush(ThemeService.GroupName),
            HorizontalAlignment = HorizontalAlignment.Left,
            TextAlignment = TextAlignment.Left,
            LineHeight = 16,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight
        };
        var expandedHead = new StackPanel();
        expandedHead.Children.Add(expandedChevron);
        expandedHead.Children.Add(expandedTitle);
        var expandedBar = new Button
        {
            Content = expandedHead,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(4),
            Style = (Style)FindResource("BoardChrome")
        };

        var icons = _library.Current.Items
            .Where(i => i.CategoryId == page.Id
                        && !string.Equals(i.ItemKind, "Widget", StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.SortOrder)
            .ToList();
        var grid = new UniformGrid
        {
            Columns = _columns,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(8, 0, 0, 0)
        };
        var iconHost = new Border
        {
            Child = grid,
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(0, 0, 8, 0)
        };
        var body = new Grid
        {
            VerticalAlignment = VerticalAlignment.Top,
            ClipToBounds = true,
            Visibility = open ? Visibility.Visible : Visibility.Collapsed
        };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(expandedBar, 0);
        Grid.SetColumn(iconHost, 1);
        body.Children.Add(expandedBar);
        body.Children.Add(iconHost);
        foreach (var item in icons)
        {
            var vm = new ItemVm(item);
            vm.LoadIcon(_icons);
            _items.Add(vm);
            var btn = new Button
            {
                DataContext = vm,
                Tag = vm,
                Style = (Style)FindResource("BoardIcon")
            };
            btn.Click += Icon_Click;
            grid.Children.Add(btn);
        }

        void Toggle()
        {
            var collapse = !_collapsed.Contains(page.Id);
            if (collapse) _collapsed.Add(page.Id);
            else _collapsed.Remove(page.Id);
            collapsedChevron.Text = "\uE76C";
            expandedChevron.Text = "\uE70D";
            SyncRules();
            AnimateSection(body, collapse, collapsedBar, expandedBar);
        }
        collapsedBar.Click += (_, _) => Toggle();
        expandedBar.Click += (_, _) => Toggle();

        collapsedBar.VerticalAlignment = VerticalAlignment.Top;
        var block = new Grid { VerticalAlignment = VerticalAlignment.Top };
        block.Children.Add(body);
        block.Children.Add(collapsedBar);
        return block;
    }

    private void SyncRules()
    {
        for (var i = 0; i < _groupRules.Count; i++)
        {
            var aboveOpen = !_collapsed.Contains(_groupIds[i]);
            var belowOpen = !_collapsed.Contains(_groupIds[i + 1]);
            _groupRules[i].Visibility = aboveOpen && belowOpen
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private static Border GroupRule() => new()
    {
        Height = 1,
        SnapsToDevicePixels = true,
        Background = new SolidColorBrush(Color.FromArgb(0x33, 0x7E, 0xC6, 0x99)),
        Margin = new Thickness(4, 1, 4, 1)
    };

    private async void Icon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ItemVm vm }) return;
        if (!vm.CanInteract) return;
        if (_launch.TryActivateExisting(vm.Model)) return;
        vm.IsLaunching = true;
        await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle);
        try
        {
            if (!_launch.TryLaunch(vm.Model, out _))
                return;
            await _launch.WaitUntilRunningAsync(vm.Model, TimeSpan.FromSeconds(4));
        }
        finally
        {
            vm.IsLaunching = false;
        }
    }

    private void AnimateSection(
        FrameworkElement body,
        bool collapse,
        UIElement collapsedHeader,
        UIElement verticalName)
    {
        if (_morphing && ReferenceEquals(_morphSection, body) && _morphCollapse == collapse)
            return;
        if (_morphing)
            FinishMorph();

        _morphHeader = collapsedHeader;
        _morphVerticalName = verticalName;
        double from;
        double to;
        if (collapse)
        {
            verticalName.Visibility = Visibility.Visible;
            collapsedHeader.Visibility = Visibility.Collapsed;
            if (body.Visibility != Visibility.Visible)
            {
                ShowSettledName(collapse);
                return;
            }
            body.ClipToBounds = true;
            from = body.ActualHeight > 1 ? body.ActualHeight : NaturalHeight(body);
            to = CollapsedTitleHeight(collapsedHeader);
            body.Height = from;
        }
        else
        {
            var collapsedH = CollapsedTitleHeight(collapsedHeader);
            collapsedHeader.Visibility = Visibility.Collapsed;
            verticalName.Visibility = Visibility.Visible;
            body.Visibility = Visibility.Visible;
            body.ClipToBounds = true;
            body.ClearValue(HeightProperty);
            to = NaturalHeight(body);
            from = collapsedH;
            if (from > to)
                from = to;
            body.Height = from;
        }

        if (Math.Abs(to - from) < 0.5)
        {
            ShowSettledName(collapse);
            return;
        }

        _morphSection = body;
        _morphCollapse = collapse;
        _morphFromH = from;
        _morphToH = to;
        _morphStartUtc = DateTime.UtcNow;
        _morphing = true;
        CompositionTarget.Rendering += OnMorphFrame;
    }

    private void OnMorphFrame(object? sender, EventArgs e)
    {
        if (_morphSection is null)
            return;
        var dur = Math.Max(0.001, MorphDuration.TotalSeconds);
        var raw = (DateTime.UtcNow - _morphStartUtc).TotalSeconds / dur;
        var done = raw >= 1;
        var t = CruiseEase(done ? 1 : raw);
        _morphSection.Height = _morphFromH + (_morphToH - _morphFromH) * t;
        ApplyWindowHeight();
        if (done)
            FinishMorph();
    }

    private void FinishMorph()
    {
        if (!_morphing && _morphSection is null && _morphHeader is null)
            return;
        var collapse = _morphCollapse;
        StopMorph();
        ShowSettledName(collapse);
    }

    private void ShowSettledName(bool collapse)
    {
        if (_morphSection is not null)
        {
            _morphSection.ClearValue(HeightProperty);
            _morphSection.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_morphVerticalName is not null)
            _morphVerticalName.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
        if (_morphHeader is not null)
            _morphHeader.Visibility = collapse ? Visibility.Visible : Visibility.Collapsed;
        _morphSection = null;
        _morphHeader = null;
        _morphVerticalName = null;
        ApplyWindowHeight();
    }

    private void StopMorph()
    {
        if (!_morphing)
            return;
        CompositionTarget.Rendering -= OnMorphFrame;
        _morphing = false;
    }

    private double CollapsedTitleHeight(UIElement header)
    {
        if (header is not FrameworkElement fe)
            return 0;
        var was = fe.Visibility;
        fe.Visibility = Visibility.Visible;
        fe.ApplyTemplate();
        var width = PageList.ActualWidth > 1
            ? PageList.ActualWidth
            : Math.Max(1, (ActualWidth > 1 ? ActualWidth : Width) - 24);
        fe.Measure(new Size(width, double.PositiveInfinity));
        var h = fe.DesiredSize.Height;
        fe.Visibility = was;
        return Math.Max(0, h);
    }

    private double NaturalHeight(FrameworkElement section)
    {
        var width = PageList.ActualWidth > 1
            ? PageList.ActualWidth
            : Math.Max(1, (ActualWidth > 1 ? ActualWidth : Width) - 24);
        section.Measure(new Size(width, double.PositiveInfinity));
        return Math.Max(0, section.DesiredSize.Height - section.Margin.Top - section.Margin.Bottom);
    }

    private void ApplyWindowHeight()
    {
        var w = ActualWidth > 1 ? ActualWidth : Width;
        if (w < 1)
            return;
        // Measure each group on its own. Measuring the list through the scroller
        // reports the current viewport and clips the last collapsed name.
        var inner = Math.Max(1, w - RootChrome.Padding.Left - RootChrome.Padding.Right);
        double listH = 0;
        foreach (UIElement child in PageList.Children)
        {
            child.InvalidateMeasure();
            child.Measure(new Size(inner, double.PositiveInfinity));
            listH += child.DesiredSize.Height;
        }
        var cap = Scroller.MaxHeight;
        if (!double.IsInfinity(cap) && cap > 0)
            listH = Math.Min(listH, cap);
        var headerH = 28d;
        if (RootChrome.Child is Panel panel
            && panel.Children.Count > 0
            && panel.Children[0] is FrameworkElement head)
        {
            headerH = head.ActualHeight > 1
                ? head.ActualHeight
                : (double.IsNaN(head.Height) ? headerH : head.Height);
        }
        var limit = Math.Max(120, _work.Height - 16);
        var h = Math.Min(limit, Math.Ceiling(RootChrome.Padding.Top + RootChrome.Padding.Bottom + headerH + listH));
        if (h < 1)
            return;
        _placing = true;
        SizeToContent = SizeToContent.Manual;
        if (Math.Abs(Height - h) >= 0.5)
            Height = h;
        if (_topPinned)
            Top = _pinnedTop;
        UpdateLayout();
        var last = LastVisibleChild(PageList);
        if (last is not null && last.ActualHeight > 0 && Scroller.ViewportHeight > 0)
        {
            var bottom = last.TranslatePoint(new Point(0, last.ActualHeight), Scroller).Y;
            var overflow = bottom - Scroller.ViewportHeight;
            if (overflow > 1 && Height + overflow <= limit)
            {
                Height = Math.Ceiling(Height + overflow);
                if (_topPinned)
                    Top = _pinnedTop;
            }
        }
        _placing = false;
    }

    private static FrameworkElement? LastVisibleChild(Panel panel)
    {
        for (var i = panel.Children.Count - 1; i >= 0; i--)
        {
            if (panel.Children[i] is FrameworkElement child && child.Visibility == Visibility.Visible)
                return child;
        }
        return null;
    }

    /// <summary>Same pace as the island: accelerate, cruise, then brake.</summary>
    private static double CruiseEase(double t)
    {
        const double accel = 0.3;
        t = Math.Clamp(t, 0, 1);
        var v = 1.0 / (1.0 - accel);
        if (t < accel)
            return v * t * t / (2 * accel);
        if (t <= 1 - accel)
            return v * accel / 2 + v * (t - accel);
        var u = t - (1 - accel);
        var beforeBrake = v * accel / 2 + v * (1 - 2 * accel);
        return beforeBrake + v * (u - u * u / (2 * accel));
    }

    private static int SnapAnimationMs(int ms)
    {
        if (ms < 100) ms = 360;
        var snapped = (int)(Math.Round(ms / 50.0) * 50);
        return (int)Math.Clamp(snapped, 100, 2000);
    }

    private void Fit()
    {
        if (_placing || _morphing)
            return;
        _placing = true;
        UpdateLayout();
        var w = ActualWidth > 1 ? ActualWidth : Width;
        var h = ActualHeight > 1 ? ActualHeight : DesiredSize.Height;
        if (!_userMoved)
            Left = Math.Round(_work.Left + (_work.Width - w) / 2);
        if (!_topPinned)
        {
            Top = Math.Round(_work.Top + Math.Max(8, (_work.Height - h) / 2));
            if (h > 1 && IsVisible)
            {
                _pinnedTop = Top;
                _topPinned = true;
                SizeToContent = SizeToContent.Manual;
                Height = h;
            }
        }
        else
        {
            Top = _pinnedTop;
        }
        _placing = false;
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_morphing)
            return;
        Fit();
    }

    private void RootChrome_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
            return;
        if (e.OriginalSource is DependencyObject src && FindAncestor<Button>(src) is not null)
            return;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        _userMoved = true;
        _topPinned = true;
        _pinnedTop = Top;
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject node) where T : DependencyObject
    {
        while (true)
        {
            if (node is T hit)
                return hit;
            var next = VisualTreeHelper.GetParent(node);
            if (next is null && node is FrameworkElement el)
                next = el.Parent;
            if (next is null)
                return null;
            node = next;
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
