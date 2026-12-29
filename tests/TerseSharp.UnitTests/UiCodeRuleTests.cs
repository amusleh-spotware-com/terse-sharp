using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UiCodeRuleTests
{
    private const string Common = "using System; using System.Collections.Generic; using System.IO; using System.Threading.Tasks; ";
    private const string Wpf = Common + "using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading;\n";
    private const string Shell = Wpf + "class Model { public string Name { get; set; } = \"\"; } class Shell : Window { TextBlock label = new TextBlock(); Model model = new Model(); public int Count { get; set; } static readonly DependencyProperty LevelProperty = DependencyProperty.Register(\"Level\", typeof(int), typeof(Shell)); public int Level { get => (int)GetValue(LevelProperty); set => SetValue(LevelProperty, value); } ";

    private static readonly CodeRuleProbe WpfProbe = new(PolicyRule.UiCode) { Others = UiStubs.Wpf };

    [Theory]
    [InlineData("Task Load() => Task.Run(() => { label.Text = \"x\"; });", "sets label.Text in Task.Run, off the UI thread", "Dispatcher.InvokeAsync(() => label.Text = \"x\")")]
    [InlineData("Task Load() => Task.Run(() => { Title = \"x\"; });", "sets Title in Task.Run, off the UI thread", "Dispatcher.InvokeAsync(() => Title = \"x\")")]
    [InlineData("Task Load() => Task.Run(() => { Level = 3; });", "sets Level in Task.Run, off the UI thread", "Dispatcher.InvokeAsync(() => Level = 3)")]
    [InlineData("Task Load(Task work) => work.ContinueWith(done => { label.Text = \"x\"; });", "sets label.Text in work.ContinueWith, off the UI thread", "Dispatcher.InvokeAsync(() => label.Text = \"x\")")]
    [InlineData("void Start(System.Timers.Timer timer) { timer.Elapsed += (_, _) => label.Text = \"x\"; }", "sets label.Text in timer.Elapsed, off the UI thread", "Dispatcher.InvokeAsync(() => label.Text = \"x\")")]
    [InlineData("void Start(System.Timers.Timer timer) { timer.Elapsed += OnTick; } void OnTick(object? sender, EventArgs e) { label.Text = \"x\"; }", "sets label.Text in timer.Elapsed, off the UI thread", "Dispatcher.InvokeAsync(() => label.Text = \"x\")")]
    [InlineData("async Task Load(Task<string> work) { label.Text = await work.ConfigureAwait(false); }", "sets label.Text after ConfigureAwait(false), off the UI thread", "await work without ConfigureAwait(false)")]
    [InlineData("async Task Load(Task work) { await work.ConfigureAwait(false); label.Text = \"x\"; }", "sets label.Text after ConfigureAwait(false), off the UI thread", "await work without ConfigureAwait(false)")]
    [InlineData("async Task Load(Task work) { await Dispatcher.InvokeAsync(async () => { await work; }); }", "await Dispatcher.InvokeAsync returns at the first await inside it, the rest and its exceptions are lost", "await await Dispatcher.InvokeAsync(...)")]
    [InlineData("async Task Load() { await Dispatcher.InvokeAsync(SaveAsync); } async Task SaveAsync() { await Task.Yield(); }", "await Dispatcher.InvokeAsync returns at the first await inside it, the rest and its exceptions are lost", "await await Dispatcher.InvokeAsync(...)")]
    [InlineData("async Task Load(Task work) { await Dispatcher.InvokeAsync(async () => { await work; }).Task.ConfigureAwait(false); }", "await Dispatcher.InvokeAsync returns at the first await inside it, the rest and its exceptions are lost", "await await Dispatcher.InvokeAsync(...)")]
    [InlineData("BitmapImage Load(Uri uri) => new BitmapImage(uri) { CacheOption = BitmapCacheOption.OnLoad };", "a BitmapImage ignores CacheOption when it is set after the constructor", "start from new BitmapImage() and set it between BeginInit() and EndInit()")]
    [InlineData("BitmapImage Load(Uri uri) { var image = new BitmapImage(); image.UriSource = uri; image.CacheOption = BitmapCacheOption.OnLoad; return image; }", "a BitmapImage ignores UriSource when it is set after the constructor", "start from new BitmapImage() and set it between BeginInit() and EndInit()")]
    [InlineData("BitmapImage Load(string path) { using var stream = File.OpenRead(path); var image = new BitmapImage(); image.BeginInit(); image.StreamSource = stream; image.EndInit(); return image; }", "image reads stream after the using has closed it", "set image.CacheOption = BitmapCacheOption.OnLoad before EndInit()")]
    [InlineData("Task<SolidColorBrush> Load() => Task.Run(() => new SolidColorBrush());", "Task.Run returns an unfrozen SolidColorBrush, which only the thread that made it can use", "keep it in a local and call Freeze() on it before the return")]
    [InlineData("Task<SolidColorBrush> Load() => Task.Run(() => { var brush = new SolidColorBrush(); brush.Opacity = 1; return brush; });", "Task.Run returns an unfrozen SolidColorBrush, which only the thread that made it can use", "call brush.Freeze() before the return")]
    [InlineData("protected override Size MeasureOverride(Size availableSize) => availableSize;", "MeasureOverride returns availableSize, which is infinite in a ScrollViewer or StackPanel", "return the size the content needs, such as the DesiredSize of the child after Measure")]
    [InlineData("protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { Count++; }", "OnPropertyChanged does not call the base, which then misses every property change", "start with base.OnPropertyChanged(e)")]
    public void Findings_ForAWindowThatBreaksWpf_SayHow(string member, string measured, string fix) => AssertFinding(WpfProbe, Shell + member + " }", measured, fix);

    [Theory]
    [InlineData("Task Load() => Task.Run(() => { Dispatcher.Invoke(() => label.Text = \"x\"); });")]
    [InlineData("Task Load() => Task.Run(() => { if (CheckAccess()) { label.Text = \"x\"; } });")]
    [InlineData("Task Load() => Task.Run(() => { var made = new TextBlock(); made.Text = \"x\"; });")]
    [InlineData("Task Load() => Task.Run(() => { var made = new TextBlock { Text = \"x\" }; });")]
    [InlineData("Task Load() => Task.Run(() => { model.Name = \"x\"; Count = 3; });")]
    [InlineData("Task Load() { var progress = new Progress<string>(text => label.Text = text); return Task.Run(() => ((IProgress<string>)progress).Report(\"x\")); }")]
    [InlineData("void Post(System.Threading.SynchronizationContext ui) { Task.Run(() => ui.Post(_ => label.Text = \"x\", null)); }")]
    [InlineData("Task Load(Task work) => work.ContinueWith(done => { label.Text = \"x\"; }, TaskScheduler.FromCurrentSynchronizationContext());")]
    [InlineData("Task Load(Task work, TaskScheduler ui) => work.ContinueWith(done => { label.Text = \"x\"; }, ui);")]
    [InlineData("void Start(System.Timers.Timer timer) { timer.SynchronizingObject = null; timer.Elapsed += (_, _) => label.Text = \"x\"; }")]
    [InlineData("async Task Load(Task work) { await work; label.Text = \"x\"; }")]
    [InlineData("async Task Load(Task work) { label.Text = \"x\"; await work.ConfigureAwait(false); }")]
    [InlineData("async Task Load(Task work) { await work.ConfigureAwait(false); await Dispatcher.InvokeAsync(() => { label.Text = \"x\"; }); }")]
    [InlineData("async Task Load(Task work) { await await Dispatcher.InvokeAsync(async () => { await work; }); }")]
    [InlineData("async Task Load(Task work) { var inner = await Dispatcher.InvokeAsync(async () => { await work; }); await inner; }")]
    [InlineData("async Task Load() { await Dispatcher.InvokeAsync(() => { Count++; }); }")]
    [InlineData("async Task Load() { await Dispatcher.InvokeAsync(Save); } void Save() { Count++; }")]
    public void Findings_ForAWindowThatKeepsItsThread_AreNone(string member) => AssertSilent(WpfProbe, Shell + member + " }");

    [Theory]
    [InlineData("BitmapImage Load(Uri uri) => new BitmapImage(uri);")]
    [InlineData("BitmapImage Load(Uri uri) { var image = new BitmapImage(); image.BeginInit(); image.UriSource = uri; image.EndInit(); return image; }")]
    [InlineData("void Begin(BitmapImage image) => image.BeginInit(); BitmapImage Load(Uri uri) { var image = new BitmapImage(); Begin(image); image.UriSource = uri; return image; }")]
    [InlineData("BitmapImage Load(string path) { using var stream = File.OpenRead(path); var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); return image; }")]
    [InlineData("BitmapImage Load(Stream stream) { var image = new BitmapImage(); image.BeginInit(); image.StreamSource = stream; image.EndInit(); return image; }")]
    [InlineData("void Load(string path) { using var stream = File.OpenRead(path); var image = new BitmapImage(); image.BeginInit(); image.StreamSource = stream; image.EndInit(); }")]
    [InlineData("Task<SolidColorBrush> Load() => Task.Run(() => { var brush = new SolidColorBrush(); brush.Freeze(); return brush; });")]
    [InlineData("Task<SolidColorBrush> Load(Action<Freezable> seal) => Task.Run(() => { var brush = new SolidColorBrush(); seal(brush); return brush; });")]
    [InlineData("Task<List<int>> Load() => Task.Run(() => new List<int>());")]
    [InlineData("protected override Size MeasureOverride(Size availableSize) => base.MeasureOverride(availableSize);")]
    [InlineData("protected override Size MeasureOverride(Size availableSize) { if (double.IsInfinity(availableSize.Width)) { return DesiredSize; } return availableSize; }")]
    [InlineData("protected override Size MeasureOverride(Size availableSize) { availableSize.Width = 5; return availableSize; }")]
    [InlineData("protected override Size MeasureOverride(Size availableSize) { if (availableSize.Width < 5) { return availableSize; } return DesiredSize; }")]
    [InlineData("protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { base.OnPropertyChanged(e); Count++; }")]
    [InlineData("void OnPropertyChanged(string name) { Count++; }")]
    public void Findings_ForAWindowThatFollowsWpf_AreNone(string member) => AssertSilent(WpfProbe, Shell + member + " }");

    internal static void AssertFinding(CodeRuleProbe probe, string source, string measured, string fix)
    {
        Assert.Empty(probe.Errors(source));

        var finding = Assert.Single(probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    internal static void AssertSilent(CodeRuleProbe probe, string source)
    {
        Assert.Empty(probe.Errors(source));
        Assert.Empty(probe.Measured(source));
    }
}
