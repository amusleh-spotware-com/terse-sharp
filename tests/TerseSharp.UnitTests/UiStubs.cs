using System.Collections.Immutable;

namespace TerseSharp.UnitTests;

internal static class UiStubs
{
    public static ImmutableArray<string> Wpf { get; } =
    [
        """
        using System;
        using System.Runtime.CompilerServices;
        using System.Threading.Tasks;
        namespace System.Windows.Threading
        {
            public abstract class DispatcherObject
            {
                public Dispatcher Dispatcher => new Dispatcher();
                public bool CheckAccess() => true;
            }
            public sealed class Dispatcher
            {
                public void Invoke(Action callback) { }
                public DispatcherOperation InvokeAsync(Action callback) => new DispatcherOperation();
                public DispatcherOperation<TResult> InvokeAsync<TResult>(Func<TResult> callback) => new DispatcherOperation<TResult>();
            }
            public class DispatcherOperation
            {
                public Task Task => Task.CompletedTask;
                public TaskAwaiter GetAwaiter() => default;
            }
            public class DispatcherOperation<TResult>
            {
                public Task<TResult> Task => throw new NotSupportedException();
                public TaskAwaiter<TResult> GetAwaiter() => default;
            }
        }
        """,
        """
        using System;
        using System.Collections;
        using System.IO;
        using System.Windows.Threading;
        namespace System.Windows
        {
            public class DependencyObject : DispatcherObject
            {
                public object GetValue(DependencyProperty property) => property;
                public void SetValue(DependencyProperty property, object? value) { }
                protected virtual void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { }
            }
            public sealed class DependencyProperty
            {
                public static DependencyProperty Register(string name, Type type, Type owner) => new DependencyProperty();
            }
            public struct DependencyPropertyChangedEventArgs { }
            public struct Size { public double Width { get; set; } public double Height { get; set; } }
            public abstract class Freezable : DependencyObject { public void Freeze() { } }
            public class FrameworkElement : DependencyObject
            {
                public object? DataContext { get; set; }
                public Size DesiredSize => default;
                protected virtual Size MeasureOverride(Size availableSize) => default;
            }
            public class Window : FrameworkElement { public string Title { get; set; } = ""; }
        }
        namespace System.Windows.Controls
        {
            public class UserControl : FrameworkElement { }
            public class TextBlock : FrameworkElement { public string Text { get; set; } = ""; }
        }
        namespace System.Windows.Data
        {
            public static class BindingOperations { public static void EnableCollectionSynchronization(IEnumerable collection, object gate) { } }
        }
        namespace System.Windows.Media
        {
            public sealed class SolidColorBrush : Freezable { public double Opacity { get; set; } }
        }
        namespace System.Windows.Media.Imaging
        {
            public enum BitmapCacheOption { Default, OnLoad }
            public sealed class BitmapImage : Freezable
            {
                public BitmapImage() { }
                public BitmapImage(Uri source) { }
                public Uri? UriSource { get; set; }
                public Stream? StreamSource { get; set; }
                public BitmapCacheOption CacheOption { get; set; }
                public void BeginInit() { }
                public void EndInit() { }
            }
        }
        """,
    ];

    public static ImmutableArray<string> Forms { get; } =
    [
        """
        using System;
        namespace System.Drawing
        {
            public class Graphics : IDisposable { public void Dispose() { } }
            public class Brush : IDisposable { public void Dispose() { } }
            public sealed class SolidBrush : Brush { }
            public static class Brushes { public static Brush Red => new SolidBrush(); }
        }
        namespace System.Windows.Forms
        {
            public class Control : IDisposable
            {
                public string Text { get; set; } = "";
                public object? Tag { get; set; }
                public IntPtr Handle => default;
                public bool InvokeRequired => false;
                public ControlCollection Controls { get; } = new ControlCollection();
                public void Invoke(Action method) { }
                public void BeginInvoke(Action method) { }
                public System.Drawing.Graphics CreateGraphics() => new System.Drawing.Graphics();
                public void Dispose() { }
                public class ControlCollection
                {
                    public int Count => 0;
                    public Control this[int index] => new Control();
                    public void Add(Control value) { }
                    public void Clear() { }
                }
            }
            public class Form : Control { }
            public class Label : Control { }
            public class PaintEventArgs : EventArgs { public System.Drawing.Graphics Graphics => new System.Drawing.Graphics(); }
        }
        """,
    ];

    public static ImmutableArray<string> Avalonia { get; } =
    [
        """
        using System;
        using System.Threading.Tasks;
        namespace Avalonia
        {
            public class AvaloniaProperty
            {
                public static StyledProperty<TValue> Register<TOwner, TValue>(string name, TValue defaultValue = default!) => new StyledProperty<TValue>();
            }
            public class StyledProperty<TValue> : AvaloniaProperty { }
            public class AvaloniaPropertyChangedEventArgs : EventArgs { }
            public struct Size { public double Width { get; } public double Height { get; } }
            public class AvaloniaObject { protected virtual void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { } }
            public class Visual : AvaloniaObject { protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) => base.OnPropertyChanged(change); }
        }
        namespace Avalonia.Layout
        {
            public class Layoutable : Visual { protected virtual Size MeasureOverride(Size availableSize) => default; }
        }
        namespace Avalonia.Controls
        {
            public class Control : Avalonia.Layout.Layoutable { public object? DataContext { get; set; } }
            public class UserControl : Control { }
            public class TextBlock : Control { public string Text { get; set; } = ""; }
        }
        namespace Avalonia.Threading
        {
            public sealed class Dispatcher
            {
                public static Dispatcher UIThread { get; } = new Dispatcher();
                public void Post(Action action) { }
                public Task InvokeAsync(Func<Task> action) => action();
            }
        }
        """,
    ];

    public static ImmutableArray<string> Maui { get; } =
    [
        """
        using System;
        namespace Microsoft.Maui.Controls
        {
            public class BindableObject
            {
                public object? BindingContext { get; set; }
                protected virtual void OnPropertyChanged(string? propertyName = null) { }
            }
            public class Element : BindableObject { }
            public class ContentView : Element { }
            public class Label : Element { public string Text { get; set; } = ""; }
            public sealed class BindableProperty
            {
                public static BindableProperty Create(string propertyName, Type returnType, Type declaringType, object? defaultValue = null, Func<BindableObject, object>? defaultValueCreator = null) => new BindableProperty();
                public static BindableProperty CreateAttached(string propertyName, Type returnType, Type declaringType, object? defaultValue) => new BindableProperty();
            }
        }
        """,
    ];

    public static ImmutableArray<string> Toolkit { get; } =
    [
        """
        using System;
        namespace CommunityToolkit.Mvvm.ComponentModel
        {
            public class ObservableObject { protected virtual void OnPropertyChanged(string? propertyName = null) { } }
            [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
            public sealed class ObservablePropertyAttribute : Attribute { }
            [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true)]
            public sealed class NotifyPropertyChangedForAttribute : Attribute { public NotifyPropertyChangedForAttribute(string propertyName) { } }
            [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true)]
            public sealed class NotifyCanExecuteChangedForAttribute : Attribute { public NotifyCanExecuteChangedForAttribute(string commandName) { } }
        }
        namespace CommunityToolkit.Mvvm.Input
        {
            public sealed class RelayCommandAttribute : Attribute { public string? CanExecute { get; set; } }
            public sealed class RelayCommand { public void NotifyCanExecuteChanged() { } }
        }
        """,
    ];
}
