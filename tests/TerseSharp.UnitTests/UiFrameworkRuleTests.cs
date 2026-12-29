using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UiFrameworkRuleTests
{
    private const string Common = "using System; using System.Collections.Generic; using System.Threading.Tasks; ";
    private const string Forms = Common + "using System.Drawing; using System.Windows.Forms;\nclass Main : Form { Label label = new Label(); ";
    private const string Avalonia = Common + "using Avalonia; using Avalonia.Controls; using Avalonia.Threading;\n";
    private const string Maui = Common + "using Microsoft.Maui.Controls;\n";

    private static readonly CodeRuleProbe FormsProbe = new(PolicyRule.UiCode) { Others = UiStubs.Forms };
    private static readonly CodeRuleProbe AvaloniaProbe = new(PolicyRule.UiCode) { Others = UiStubs.Avalonia };
    private static readonly CodeRuleProbe MauiProbe = new(PolicyRule.UiCode) { Others = UiStubs.Maui };

    [Theory]
    [InlineData("Task Load() => Task.Run(() => { label.Text = \"x\"; });", "sets label.Text in Task.Run, off the UI thread", "BeginInvoke(() => label.Text = \"x\")")]
    [InlineData("Main() { Invoke(() => label.Text = \"x\"); }", "calls Invoke in the constructor of Main, before the window handle exists", "run the code directly, the constructor is on the UI thread, or call it in OnHandleCreated")]
    [InlineData("Main() { this.BeginInvoke(() => { }); }", "calls BeginInvoke in the constructor of Main, before the window handle exists", "run the code directly, the constructor is on the UI thread, or call it in OnHandleCreated")]
    [InlineData("void Draw(PaintEventArgs e) { using var canvas = e.Graphics; }", "disposes e.Graphics, which the framework still uses", "use e.Graphics without using")]
    [InlineData("void Draw(PaintEventArgs e) { using (e.Graphics) { } }", "disposes e.Graphics, which the framework still uses", "use e.Graphics without using")]
    [InlineData("void Draw() { using (var red = Brushes.Red) { } }", "disposes Brushes.Red, which the framework still uses", "use Brushes.Red without using")]
    [InlineData("void Fill() { Controls.Clear(); Controls.Add(new Label()); }", "Controls.Clear() removes the old controls and does not dispose them", "dispose them instead: while (Controls.Count > 0) Controls[0].Dispose()")]
    [InlineData("void Fill() { Controls.Clear(); var made = new Label(); Controls.Add(made); }", "Controls.Clear() removes the old controls and does not dispose them", "dispose them instead: while (Controls.Count > 0) Controls[0].Dispose()")]
    public void Findings_ForAFormThatBreaksWinForms_SayHow(string member, string measured, string fix) => UiCodeRuleTests.AssertFinding(FormsProbe, Forms + member + " }", measured, fix);

    [Theory]
    [InlineData("Task Load() => Task.Run(() => { label.Tag = 3; });")]
    [InlineData("Task Load() => Task.Run(() => { if (!InvokeRequired) { label.Text = \"x\"; } });")]
    [InlineData("Task Load() => Task.Run(() => { BeginInvoke(() => label.Text = \"x\"); });")]
    [InlineData("void Load() { Invoke(() => { }); }")]
    [InlineData("Main() { var handle = Handle; Invoke(() => { }); }")]
    [InlineData("Main(Action done) { done.Invoke(); }")]
    [InlineData("void Draw() { using var canvas = CreateGraphics(); }")]
    [InlineData("void Draw() { using var red = new SolidBrush(); }")]
    [InlineData("void Draw(PaintEventArgs e) { var canvas = e.Graphics; }")]
    [InlineData("void Show(Label page) { Controls.Clear(); Controls.Add(page); }")]
    [InlineData("void Fill() { while (Controls.Count > 0) { Controls[0].Dispose(); } Controls.Clear(); Controls.Add(new Label()); }")]
    public void Findings_ForAFormThatFollowsWinForms_AreNone(string member) => UiCodeRuleTests.AssertSilent(FormsProbe, Forms + member + " }");

    [Theory]
    [InlineData("class Card : UserControl { TextBlock label = new TextBlock(); Task Load() => Task.Run(() => { label.Text = \"x\"; }); }", "sets label.Text in Task.Run, off the UI thread", "Dispatcher.UIThread.Post(() => label.Text = \"x\")")]
    [InlineData("class Card : UserControl { public static readonly StyledProperty<List<int>> RowsProperty = AvaloniaProperty.Register<Card, List<int>>(\"Rows\", new List<int>()); }", "all instances share the one List given as the default value", "leave the default out and set new List<int>() in the constructor")]
    [InlineData("class Card : UserControl { protected override Size MeasureOverride(Size available) { return available; } }", "MeasureOverride returns available, which is infinite in a ScrollViewer or StackPanel", "return the size the content needs, such as the DesiredSize of the child after Measure")]
    [InlineData("class Card : UserControl { protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { } }", "OnPropertyChanged does not call the base, which then misses every property change", "start with base.OnPropertyChanged(change)")]
    [InlineData("class Card : UserControl { public static readonly StyledProperty<int> SizeProperty = AvaloniaProperty.Register<Card, int>(\"Size\"); Card() { DataContext = this; } }", "DataContext = this breaks the bindings its users set on Card", "set the DataContext of the root element inside Card instead")]
    public void Findings_ForAControlThatBreaksAvalonia_SayHow(string source, string measured, string fix) => UiCodeRuleTests.AssertFinding(AvaloniaProbe, Avalonia + source, measured, fix);

    [Theory]
    [InlineData("class Card : UserControl { async Task Load(Task work) { await Dispatcher.UIThread.InvokeAsync(async () => { await work; }); } }")]
    [InlineData("class Card : UserControl { public static readonly StyledProperty<string> NameProperty = AvaloniaProperty.Register<Card, string>(\"Name\", \"x\"); }")]
    [InlineData("class Store : AvaloniaObject { protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { } }")]
    [InlineData("class Page : UserControl { Page() { DataContext = this; } }")]
    [InlineData("class Card : UserControl { public static readonly StyledProperty<int> SizeProperty = AvaloniaProperty.Register<Card, int>(\"Size\"); Card(Control root) { root.DataContext = this; } }")]
    public void Findings_ForAControlThatFollowsAvalonia_AreNone(string source) => UiCodeRuleTests.AssertSilent(AvaloniaProbe, Avalonia + source);

    [Theory]
    [InlineData("BindableProperty.Create(\"Size\", typeof(int), typeof(Card), 1)", "WidthProperty registers the name Size, so XAML and bindings do not find it", "pass \"Width\" as its name")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(int), typeof(Label), 1)", "WidthProperty is registered for Label, not for Card", "pass typeof(Card)")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(double), typeof(Card), 1)", "the default 1 of WidthProperty is int, not double", "write the default as double, the type initializer throws on any other type")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(List<int>), typeof(Card), new List<int>())", "all instances share the one List given as the default value", "pass defaultValueCreator: static _ => new List<int>() instead")]
    public void Findings_ForAPropertyThatBreaksMaui_SayHow(string created, string measured, string fix) => UiCodeRuleTests.AssertFinding(MauiProbe, Card(created), measured, fix);

    [Theory]
    [InlineData("BindableProperty.Create(\"Width\", typeof(double), typeof(Card), 1d)")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(double?), typeof(Card), 1d)")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(object), typeof(Card), 1)")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(string), typeof(Card), null)")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(int), typeof(ContentView), 1)")]
    [InlineData("BindableProperty.CreateAttached(\"Width\", typeof(int), typeof(Label), 1)")]
    [InlineData("BindableProperty.Create(\"Width\", typeof(List<int>), typeof(Card), defaultValueCreator: static _ => new List<int>())")]
    public void Findings_ForAPropertyThatFollowsMaui_AreNone(string created) => UiCodeRuleTests.AssertSilent(MauiProbe, Card(created));

    private static string Card(string created) => Maui + "class Card : ContentView { public static readonly BindableProperty WidthProperty = " + created + "; }";
}
