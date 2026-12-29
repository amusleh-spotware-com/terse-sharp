using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UiViewModelRuleTests
{
    private const string Usings = "using System; using System.Collections.Generic; using System.Collections.ObjectModel; using System.Threading.Tasks; using System.Windows.Data; using CommunityToolkit.Mvvm.ComponentModel; using CommunityToolkit.Mvvm.Input;\n";
    private const string Person = Usings + "partial class Person : ObservableObject { public string First { get => first; set => first = value; } public RelayCommand SaveCommand { get; } = new RelayCommand(); ";
    private const string Feed = Usings + "class Feed { public ObservableCollection<int> Items { get; } = new ObservableCollection<int>(); List<int> kept = new List<int>(); object gate = new object(); ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.UiCode) { Others = [.. UiStubs.Wpf, .. UiStubs.Toolkit] };

    [Theory]
    [InlineData("[ObservableProperty] string first = \"\"; public string Full => First + \"!\";", "Full is not told when First changes", "add [NotifyPropertyChangedFor(nameof(Full))] to first")]
    [InlineData("[ObservableProperty] string first = \"\"; public string Full { get { return this.first; } }", "Full is not told when First changes", "add [NotifyPropertyChangedFor(nameof(Full))] to first")]
    [InlineData("[ObservableProperty] string first = \"\"; [RelayCommand(CanExecute = nameof(CanSave))] void Save() { } bool CanSave() => First.Length > 0;", "SaveCommand is not told when First changes, its CanExecute reads it", "add [NotifyCanExecuteChangedFor(nameof(SaveCommand))] to first")]
    [InlineData("[ObservableProperty] string first = \"\"; [RelayCommand(CanExecute = nameof(CanSave))] Task OnSaveAsync() => Task.CompletedTask; public bool CanSave => First.Length > 0;", "SaveCommand is not told when First changes, its CanExecute reads it", "add [NotifyCanExecuteChangedFor(nameof(SaveCommand))] to first")]
    public void Findings_ForAnObservablePropertyNobodyHears_NameTheAttribute(string members, string measured, string fix) => UiCodeRuleTests.AssertFinding(Probe, Person + members + " }", measured, fix);

    [Theory]
    [InlineData("[ObservableProperty, NotifyPropertyChangedFor(nameof(Full))] string first = \"\"; public string Full => First + \"!\";")]
    [InlineData("[ObservableProperty] string first = \"\"; public string Full => First + \"!\"; void Tell() => OnPropertyChanged(nameof(Full));")]
    [InlineData("[ObservableProperty] string first = \"\"; public string Full => First + \"!\"; void Tell() => OnPropertyChanged(string.Empty);")]
    [InlineData("[ObservableProperty] string first = \"\"; public string Full => First + \"!\"; protected override void OnPropertyChanged(string? name = null) { }")]
    [InlineData("[ObservableProperty] string first = \"\"; string Full => First + \"!\";")]
    [InlineData("[ObservableProperty] string first = \"\"; public string Label => nameof(First);")]
    [InlineData("[ObservableProperty] string first = \"\"; public Person Child => new Person { First = \"x\" };")]
    [InlineData("[ObservableProperty] string first = \"\"; Person? parent = null; public string? Mother => parent?.First;")]
    [InlineData("[ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveCommand))] string first = \"\"; [RelayCommand(CanExecute = nameof(CanSave))] void Save() { } bool CanSave() => First.Length > 0;")]
    [InlineData("[ObservableProperty] string first = \"\"; void Tell() => SaveCommand.NotifyCanExecuteChanged(); [RelayCommand(CanExecute = nameof(CanSave))] void Save() { } bool CanSave() => First.Length > 0;")]
    [InlineData("[ObservableProperty] string first = \"\"; [RelayCommand(CanExecute = nameof(CanSave))] void Save() { } bool CanSave() => true;")]
    [InlineData("string first = \"\"; public string Full => First + \"!\";")]
    public void Findings_ForAnObservablePropertyThatTells_AreNone(string members) => UiCodeRuleTests.AssertSilent(Probe, Person + members + " }");

    [Theory]
    [InlineData("Task Load() => Task.Run(() => { Items.Add(1); });")]
    [InlineData("Task Load() => Task.Run(() => Items.Clear());")]
    public void Findings_ForABoundCollectionChangedInTheBackground_SayWhereItBelongs(string member) =>
        UiCodeRuleTests.AssertFinding(Probe, Feed + member + " }", "changes Items in Task.Run, off the UI thread", "collect the items there and change Items after the await");

    [Theory]
    [InlineData("Task Load() => Task.Run(() => { kept.Add(1); });")]
    [InlineData("Task Load() => Task.Run(() => { lock (gate) { Items.Add(1); } });")]
    [InlineData("Feed() { BindingOperations.EnableCollectionSynchronization(Items, gate); } Task Load() => Task.Run(() => { Items.Add(1); });")]
    [InlineData("Task Load() => Task.Run(() => { var made = new Feed(); made.Items.Add(1); });")]
    [InlineData("async Task Load() { await Task.Run(() => 1); Items.Add(1); }")]
    public void Findings_ForACollectionChangedSafely_AreNone(string member) => UiCodeRuleTests.AssertSilent(Probe, Feed + member + " }");
}
