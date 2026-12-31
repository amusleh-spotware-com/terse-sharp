namespace TerseSharp.UnitTests.Impact.Net;

internal static class NetSource
{
    private const string Separator = "### ";

    public static IEnumerable<(string Path, string Text)> Files() => Text
        .ReplaceLineEndings("\n")
        .Split(Separator, StringSplitOptions.RemoveEmptyEntries)
        .Select(static part => (Path: part[..part.IndexOf('\n', StringComparison.Ordinal)], Text: part[(part.IndexOf('\n', StringComparison.Ordinal) + 1)..].TrimEnd('\n') + "\n"));

    private const string Text = """"
        ### Lib/Friends.cs
        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Friend")]
        [assembly: System.CLSCompliant(true)]
        ### Lib/Secret.cs
        namespace Lib;
        internal static class Secret { internal static int Go() => 1; }
        ### Friend/UseSecret.cs
        namespace Friend;
        public static class UseSecret { public static int F() => Lib.Secret.Go(); }
        ### Lib/Shape.cs
        namespace Lib;
        public abstract class Shape { public abstract int Area(); }
        ### App/Circle.A.cs
        namespace App;
        public partial class Circle { public int R => 1; }
        ### App/Circle.B.cs
        namespace App;
        public partial class Circle : Lib.Shape { public override int Area() => 3; }
        ### Lib/Node.cs
        namespace Lib;
        public abstract class Node { protected Node(int size) { } }
        ### App/Leaf.A.cs
        namespace App;
        public partial class Leaf { public Leaf() : base(1) { } }
        ### App/Leaf.B.cs
        namespace App;
        public partial class Leaf : Lib.Node { }
        ### Lib/Plug.cs
        namespace Lib;
        public abstract class Plug { public void Go() { } }
        ### App/MyPlug.cs
        namespace App;
        public class MyPlug : Lib.Plug { }
        ### Lib/IPort.cs
        namespace Lib;
        public interface IPort { void Open(); }
        ### App/Port.cs
        namespace App;
        public class Port : Lib.IPort { public void Open() { } }
        ### Lib/Person.cs
        namespace Lib;
        public class Person { public string Title { get; set; } = ""; }
        ### App/Worker.cs
        namespace App;
        public class Worker : Lib.Person { }
        ### App/Hire.cs
        namespace App;
        public static class Hire { public static object Do() => new Worker(); }
        ### App/Alias.cs
        global using Px = Lib.Person;
        ### App/UseAlias.cs
        namespace App;
        public static class UseAlias { public static object F() => new Px(); }
        ### Lib/V1/Order.cs
        namespace Lib.V1;
        public class Order { public int Old; }
        public static class Codes { public const int One = 1; }
        ### Lib/V2/Order.cs
        namespace Lib.V2;
        public class Order { public int Fresh; }
        public static class Codes { public const int One = 5; }
        ### Lib/Desk.cs
        using Lib.V1;

        namespace Lib;

        public class Desk { public Order Take() => new(); }
        ### App/UseDesk.cs
        namespace App;
        public static class UseDesk { public static int F(Lib.Desk desk) => desk.Take().Old; }
        ### Lib/Shelf.cs
        using Lib.V1;

        namespace Lib;

        internal class Shelf { public Order Hold() => new(); }
        ### Lib/UseShelf.cs
        namespace Lib;
        internal static class UseShelf { public static int F(Shelf shelf) => shelf.Hold().Old; }
        ### Lib/Sub.cs
        using Lib.V1;

        namespace Lib;

        public class Sub : Order { }
        ### App/UseSub.cs
        namespace App;
        public static class UseSub { public static int F(Lib.Sub sub) => sub.Old; }
        ### Lib/DrawerTop.cs
        using Lib.V1;

        namespace Lib;

        public class DrawerTop { public Order Top { get { return new(); } } }
        ### Lib/DrawerSide.cs
        using Lib.V1;

        namespace Lib;

        public class DrawerSide { public Order Side = new(); }
        ### Lib/DrawerIn.cs
        using Lib.V1;

        namespace Lib;

        public class DrawerIn { public DrawerIn(Order order) { } }
        ### Lib/OwnDrawers.cs
        namespace Lib;
        internal static class OwnDrawers { public static int F(DrawerTop top, DrawerSide side) => top.Top.Old + side.Side.Old; public static object G() => new DrawerIn(new Lib.V1.Order()); }
        ### App/UseDrawers.cs
        namespace App;
        public static class UseDrawers { public static int F(Lib.DrawerTop top, Lib.DrawerSide side) => top.Top.Old + side.Side.Old; public static object G() => new Lib.DrawerIn(new Lib.V1.Order()); }
        ### Lib/K1/Gear.cs
        namespace Lib.K1;
        public class Gear { public int Old; }
        ### Lib/Crate.cs
        namespace Lib
        {
            using K1;

            public class Crate { public Gear Take() => new(); }
        }
        ### App/UseCrate.cs
        namespace App;
        public static class UseCrate { public static int F(Lib.Crate crate) => crate.Take().Old; }
        ### Lib/Vault.cs
        using Lib.V1;

        namespace Lib;

        public class Vault<TItem> : Order where TItem : Order { public TItem Keep(TItem item) => item; }
        ### App/UseVault.cs
        namespace App;
        public static class UseVault { public static int F() => new Lib.Vault<Lib.V1.Order>().Old; }
        ### Lib/Spread.A.cs
        namespace Lib;
        public partial class Spread { internal System.Action Weak { get; } = () => { var at = 1; at = at; }; public int Size { get; } = Api.Get(3); public int Go() => 1; }
        ### Lib/Spread.B.cs
        namespace Lib;
        public partial class Spread { public Spread() { } }
        ### Lib/Lone.A.cs
        namespace Lib;
        public partial class Lone { internal System.Action Weak { get; } = () => { var at = 1; at = at; }; }
        ### Lib/Lone.B.cs
        namespace Lib;
        public partial class Lone { public Lone() { } }
        ### Lib/Ring.A.cs
        namespace Lib;
        public partial class Ring { public int Go() => size; }
        ### Lib/Ring.B.cs
        namespace Lib;
        public partial class Ring(int size) { }
        ### Lib/Pair.A.cs
        namespace Lib;
        public partial class Pair { public string Label { get; set; } public int Go() => 1; }
        ### Lib/Pair.B.cs
        namespace Lib;
        public partial class Pair { public Pair() { Label = ""; } }
        ### Lib/Elder.cs
        namespace Lib;
        public class Elder { }
        ### Lib/Younger.cs
        namespace Lib;
        public class Younger : Elder { public int gain() => 1; }
        ### Mid/Marks.cs
        [assembly: System.CLSCompliant(true)]
        ### Mid/Youth.cs
        namespace Mid;
        public class Youth : Lib.Elder { public int gain() => 2; }
        ### Lib/Dusk.cs
        namespace Lib;
        public class Dusk { }
        ### Lib/LowDusk.cs
        namespace Lib;
        internal class dusk { }
        ### Lib/Husk.cs
        namespace Lib;
        public class Husk { public class Grain { } }
        ### Lib/UseHusk.cs
        using static Lib.Husk;
        namespace Lib;
        public static class UseHusk { public static Husk Get() => new(); }
        public static class UseGrain { public static Grain Get() => new(); }
        ### Lib/OnlyGrain.cs
        using static Lib.Husk;
        namespace Lib;
        public static class OnlyGrain { public static Grain Get() => new(); }
        ### Mid/TakeHusk.cs
        namespace Mid;
        public class TakeHusk : Lib.Husk { public Grain Get() => new(); }
        ### App/Wide.A.cs
        namespace App;
        public partial class Wide { public int Size { get; } = Lib.Api.Get(4); public int Go() => 1; }
        ### App/Wide.B.cs
        namespace App;
        public partial class Wide { public Wide() { } }
        ### Lib/Twin.cs
        namespace Lib;
        public class Twin { public int Go() => 1; }
        ### Lib/LowTwin.cs
        namespace Lib;
        public class twin { public int Go() => 1; }
        ### Tool/Odd.cs
        namespace Tool;
        internal static class Odd { private static void Main(int count) { } public static int Go() => 1; }
        ### Lib/Inside.cs
        namespace Lib
        {
            using Lib.V1;

            public class Inside { public Order Take() => new(); }
        }
        ### App/UseInside.cs
        namespace App;
        public static class UseInside { public static int F(Lib.Inside inside) => inside.Take().Old; }
        ### Lib/Shown.cs
        using Lib.V1;

        namespace Lib;

        public static class Shown { public const int Number = Codes.One; }
        ### App/UseShown.cs
        namespace App;
        public static class UseShown { public static int F(int n) { switch (n) { case Lib.Shown.Number: return 1; case 5: return 2; default: return 3; } } }
        ### Lib/Globe.cs
        public class Globe { public int Wide; }
        namespace Lib.V2 { public class Globe { public int Narrow; } }
        ### Lib/Atlas.cs
        namespace Other
        {
            public class Atlas { public Globe Get() => new(); }
        }
        ### App/UseAtlas.cs
        namespace App;
        public static class UseAtlas { public static int F(Other.Atlas atlas) => atlas.Get().Wide; }
        ### Lib/Notes.cs
        namespace Lib;

        #nullable disable
        public class NoteA
        {
            public void Put(string s) { }
        }
        #nullable restore
        public class NoteB
        {
        }
        ### App/UseNotes.cs
        namespace App;
        public static class UseNotes { public static void F(Lib.NoteA note) => note.Put(null); }
        ### Lib/Engine.cs
        namespace Lib;
        public class Engine { public void Run() { } }
        ### App/IRun.cs
        namespace App;
        public interface IRun { void Run(); }
        ### App/Car.A.cs
        namespace App;
        public partial class Car : IRun { }
        ### App/Car.B.cs
        namespace App;
        public partial class Car : Lib.Engine { }
        ### Lib/Mold.cs
        namespace Lib;
        public abstract class Mold { public int Size => 1; }
        ### App/Half.cs
        namespace App;
        public partial class Half { public int Twice => Size * 2; }
        ### Lib/OwnMold.cs
        namespace Lib;
        public abstract class OwnMold { public int Size => 1; }
        ### Lib/OwnHalf.cs
        namespace Lib;
        public partial class OwnHalf { public int Twice => Size * 2; }
        ### Lib/Kind.cs
        namespace Lib;
        public enum Kind { One, Two }
        ### App/UseKind.cs
        namespace App;
        #pragma warning disable CS8524
        public static class UseKind { public static int F(Lib.Kind kind) => kind switch { Lib.Kind.One => 1, Lib.Kind.Two => 2 }; }
        ### Lib/Tok.cs
        namespace Lib;
        public class Tok { public int N => 1; }
        public class Box { public Tok Cur() => new(); }
        ### App/UseTok.cs
        namespace App;
        public static class UseTok { public static int? F(Lib.Box box) => box.Cur()?.N; }
        ### Lib/Cell.cs
        namespace Lib;
        internal class Cell { internal int N; }
        ### Lib/Writer.cs
        namespace Lib;
        internal static class Writer { public static void W(Cell cell) => cell.N = 1; }
        ### Lib/Reader.cs
        namespace Lib;
        internal static class Reader { public static int R(Cell cell) => cell.N; }
        ### Lib/Beast.cs
        namespace Lib;
        internal class Beast { public string Title { get; set; } = ""; }
        ### Lib/Hound.cs
        namespace Lib;
        internal class Hound : Beast { }
        ### Lib/Kennel.cs
        namespace Lib;
        internal static class Kennel { public static object Do() => new Hound(); }
        ### Lib/Form.cs
        namespace Lib;
        internal abstract class Form { public int Size => 1; }
        ### Lib/MainForm.Designer.cs
        namespace Lib;
        internal partial class MainForm { }
        ### Lib/MainForm.cs
        namespace Lib;
        internal partial class MainForm : Form { }
        ### Lib/Hush.cs
        namespace Lib;
        internal sealed class ObsoleteAttribute(string text, bool error) : System.Attribute { public string Text => text; public bool Error => error; }
        ### Lib/Old.cs
        namespace Lib;
        public static class Old
        {
            [Obsolete("no", true)]
            public static void Go() { }
        }
        ### App/UseOld.cs
        namespace App;
        public static class UseOld { public static void F() => Lib.Old.Go(); }
        ### Lib/Conv.cs
        namespace Lib;
        public class Money
        {
            public int N => 1;
            public static implicit operator int(Money money) => money.N;
        }
        public class Purse { public Money Take() => new(); }
        ### App/UseConv.cs
        namespace App;
        public static class UseConv { public static int F(Lib.Purse purse) => purse.Take(); }
        ### Lib/Limits.cs
        namespace Lib;
        public static class Limits
        {
            private const int Inner = 1;
            public const int Shown = Inner + 1;
        }
        ### App/UseLimits.cs
        namespace App;
        public static class UseLimits { public static int F(int n) { switch (n) { case Lib.Limits.Shown: return 1; case 5: return 2; default: return 3; } } }
        ### Lib/Api.cs
        namespace Lib;
        public static class Api
        {
            public static int Get(int n)
            {
                return n;
            }
        }
        ### App/UseApi.cs
        namespace App;
        public static class UseApi { public static int F() => Lib.Api.Get(1); }
        ### Lib/Flow.cs
        using System.Runtime.CompilerServices;
        namespace Lib;
        [AsyncMethodBuilder(typeof(FlowBuilder))]
        public class Flow { }
        public struct FlowBuilder
        {
            public static FlowBuilder Create() => default;
            public Flow Task => new();
            public void Start<TMachine>(ref TMachine machine) where TMachine : IAsyncStateMachine => machine.MoveNext();
            public void SetStateMachine(IAsyncStateMachine machine) { }
            public void SetResult() { }
            public void SetException(System.Exception error) { }
            public void AwaitOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine) where TAwaiter : INotifyCompletion where TMachine : IAsyncStateMachine { }
            public void AwaitUnsafeOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine) where TAwaiter : ICriticalNotifyCompletion where TMachine : IAsyncStateMachine { }
        }
        ### App/UseFlow.cs
        namespace App;
        public static class UseFlow { public static async Lib.Flow F() => await System.Threading.Tasks.Task.Yield(); }
        ### Lib/MarkAttribute.cs
        namespace Lib;
        public class MarkAttribute : System.Attribute { public string Text { get; set; } = ""; }
        ### App/StampAttribute.cs
        namespace App;
        public sealed class StampAttribute : Lib.MarkAttribute { }
        ### App/UseStamp.cs
        namespace App;
        [Stamp]
        public static class UseStamp { }
        ### App/Maker.cs
        namespace App;
        public static class Maker { public static TItem Make<TItem>() where TItem : new() => new TItem(); public static void Take<TItem>(TItem item) where TItem : new() { } }
        ### App/UseMaker.cs
        namespace App;
        public static class UseMaker { public static object F() => Maker.Make<Worker>(); public static void G() => Maker.Take(Lib.CrewSource.Get()); }
        ### Lib/Crew.cs
        namespace Lib;
        public class Crew { public int Hands; }
        ### Lib/CrewSource.cs
        namespace Lib;
        public static class CrewSource { public static Crew Get() => null!; }
        ### Lib/Root.cs
        namespace Lib;
        public abstract class Root { internal abstract void Hook(); }
        public abstract class Limb : Root { internal override void Hook() { } }
        ### App/UseLimb.cs
        namespace App;
        public class UseLimb : Lib.Limb { }
        ### Lib/Grand.cs
        namespace Lib;
        public class Grand { protected int Seed; public virtual void Wake() { } }
        ### Mid/Parent.cs
        namespace Mid;
        public class Parent : Lib.Grand { public Lib.V1.Order Pass() => new(); }
        ### App/Child.A.cs
        namespace App;
        public partial class Child { public int Grown => Seed; }
        ### App/Child.B.cs
        namespace App;
        public partial class Child : Mid.Parent { public override void Wake() { } }
        ### App/UsePass.cs
        namespace App;
        public static class UsePass { public static int F(Mid.Parent parent) => parent.Pass().Old; }
        ### Lib/Nest.cs
        namespace Lib;
        public class Nest { public class Inner { public int N; } }
        ### App/NestUser.cs
        namespace App;
        public class NestUser : Lib.Nest { public int F(Inner inner) => inner.N; }
        ### Lib/Cov.cs
        namespace Lib;
        public abstract class Cov { public abstract object Make(); }
        ### App/CovImpl.cs
        namespace App;
        public class CovImpl : Lib.Cov { public override string Make() => ""; }
        ### Lib/Hide.cs
        namespace Lib;
        public class Hide { public int Kept => 1; }
        ### App/Hider.cs
        namespace App;
        public class Hider : Lib.Hide { public int Later => 1; }
        ### Lib/Ext.cs
        namespace Lib;
        public static class Ext { public static int Twice(this int n) => n * 2; }
        ### App/UseExt.cs
        using Lib;
        namespace App;
        public static class UseExt { public static int F() => 3.Twice(); }
        ### Lib/Seq.cs
        namespace Lib;
        public class SeqBase { }
        public class Seq : SeqBase { public System.Collections.Generic.List<int>.Enumerator GetEnumerator() => default; }
        public static class SeqSource { public static Seq Get() => new(); }
        ### App/UseSeq.cs
        namespace App;
        public static class UseSeq { public static void F() { foreach (var item in Lib.SeqSource.Get()) { } } }
        ### Lib/Duo.cs
        namespace Lib;
        public class DuoBase { public void Deconstruct(out int left, out int right) { left = 1; right = 2; } }
        public class Duo : DuoBase { }
        public static class DuoSource { public static Duo Get() => new(); }
        ### App/UseDuo.cs
        namespace App;
        public static class UseDuo { public static int F() { var (left, right) = Lib.DuoSource.Get(); return left + right; } }
        ### Lib/Soon.cs
        namespace Lib;
        public class Soon { public System.Runtime.CompilerServices.TaskAwaiter GetAwaiter() => default; }
        public static class SoonSource { public static Soon Get() => new(); }
        ### App/UseSoon.cs
        namespace App;
        public static class UseSoon { public static async System.Threading.Tasks.Task F() => await Lib.SoonSource.Get(); }
        ### Lib/Bag.cs
        namespace Lib;
        public class Bag : System.Collections.IEnumerable { public void Add(int item) { } public System.Collections.IEnumerator GetEnumerator() => null!; }
        ### App/UseBag.cs
        namespace App;
        public static class UseBag { public static object F() => new Lib.Bag { 1, 2 }; }
        ### Lib/Hold.cs
        namespace Lib;
        public ref struct Hold { public void Dispose() { } }
        public static class HoldSource { public static Hold Get() => default; }
        ### App/UseHold.cs
        namespace App;
        public static class UseHold { public static void F() { using var hold = Lib.HoldSource.Get(); } }
        ### Lib/Spot.cs
        namespace Lib.Spots;
        public class Spot { public int X; }
        ### Lib/SpotSource.cs
        using Lib.Spots;
        namespace Lib;
        public static class SpotSource { public static Spot Get() => new(); }
        ### App/UseSpot.cs
        namespace App;
        public static class UseSpot { public static int F() => Lib.SpotSource.Get().X; }
        ### Lib/Stale.cs
        namespace Lib;
        public static class Stale
        {
            public static void Go() { }
        }
        ### App/UseStale.cs
        namespace App;
        public static class UseStale { public static void F() => Lib.Stale.Go(); }
        ### Lib/Init.cs
        namespace Lib;
        internal static class Init { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Go() { } }
        ### Lib/IMath.cs
        namespace Lib;
        public interface IMath { int Sum(); }
        public static class MathSource { public static IMath Get() => null!; }
        ### App/Taker.cs
        namespace App;
        public static class Taker { public static void Take<TItem>(TItem item) { } public static void F() => Take(Lib.MathSource.Get()); }
        ### Lib/Tools.cs
        namespace Lib;
        public static class Tools { public static int Work() => 1; }
        ### App/UseTools.cs
        using static Lib.Tools;
        namespace App;
        public static class UseTools { public static int F() => Work(); }
        ### Lib/Named.cs
        namespace Lib;
        public class Named { public string Name { get; set; } = ""; }
        ### App/UseNamed.cs
        namespace App;
        public static class UseNamed { public static int F(Lib.Named named) => named.Name.Length; }
        ### Lib/Split.A.cs
        namespace Lib;
        internal partial class Split { public Split() { } }
        ### Lib/Split.B.cs
        namespace Lib;
        internal partial class Split { public int Count2 => 1; }
        ### Lib/Rec.cs
        namespace Lib;
        public record Rec(int X) { public int Y => X; }
        ### App/RecChild.cs
        namespace App;
        public record RecChild(int X, int Z) : Lib.Rec(X);
        ### Lib/IExp.cs
        namespace Lib;
        public interface IExp { void Go(); }
        ### App/Exp.cs
        namespace App;
        public class Exp : Lib.IExp { void Lib.IExp.Go() { } }
        ### Lib/Fn.cs
        namespace Lib;
        public delegate int Fn(int x);
        public static class FnUser { public static void Use(Fn fn) { } }
        ### App/UseFn.cs
        namespace App;
        public static class UseFn { public static void F() => Lib.FnUser.Use(x => x); }
        ### Lib/Grid.cs
        namespace Lib;
        public class Grid { public int this[int at] => at; }
        public static class GridSource { public static Grid Get() => new(); }
        ### App/UseGrid.cs
        namespace App;
        public static class UseGrid { public static int F() => Lib.GridSource.Get()[0]; }
        ### Lib/Open.A.cs
        namespace Lib;
        public partial class Open { public int Wall => 1; }
        ### Lib/Open.B.cs
        namespace Lib;
        partial class Open { public int Door => 1; }
        ### App/UseOpen.cs
        namespace App;
        public static class UseOpen { public static int F(Lib.Open open) => open.Door; }
        ### Lib/Extent.cs
        namespace Lib;
        public readonly record struct Extent(int From, int To) { public int Length => To - From; public int Zero() => 0; }
        public struct Kept(string name, int count) { public int Twice() => count * 2; public int One() => 1; }
        ### App/UseExtent.cs
        namespace App;
        public static class UseExtent { public static int F() => new Lib.Extent(1, 2).Length; public static void P<TPlain>() where TPlain : unmanaged { } public static void Q() => P<Lib.Kept>(); }
        ### Lib/Cover.cs
        namespace Lib;
        public struct Cover(string name) { public int One() { var name = "a"; return name.Length; } }
        public struct Lid(string name) { public int One() => nameof(name).Length; }
        ### Lib/Slab.A.cs
        namespace Lib;
        public partial struct Slab(string name) { }
        ### Lib/Slab.B.cs
        namespace Lib;
        public partial struct Slab { public int One() => 1; }
        ### App/UseCover.cs
        namespace App;
        public static class UseCover { public static void Q() => UseExtent.P<Lib.Cover>(); }
        ### App/UseLid.cs
        namespace App;
        public static class UseLid { public static void Q() => UseExtent.P<Lib.Lid>(); }
        ### App/UseSlab.cs
        namespace App;
        public static class UseSlab { public static void Q() => UseExtent.P<Lib.Slab>(); }
        ### App/Flare.A.cs
        namespace App;
        public partial class Flare { public int Size { get; } = Lit(); private static int Lit() => 1; public int Go() => 1; }
        ### App/Flare.B.cs
        namespace App;
        public partial class Flare { public Flare() { } }
        ### Lib/Struct.cs
        namespace Lib;
        public struct Dot { public int X; }
        ### App/UseDot.cs
        namespace App;
        public static class UseDot { public static Lib.Dot F() { Lib.Dot dot; dot.X = 1; return dot; } }
        ### App/TwoFaces.cs
        namespace App;
        public class TwoFaces : Lib.ILeft, Lib.IRight { }
        ### Lib/IFace.cs
        namespace Lib;
        public interface IFace { int Face() => 0; }
        public interface ILeft : IFace { }
        public interface IRight : IFace { }
        ### App/Local.cs
        namespace App;
        public static class Local
        {
            public static int F()
            {
                return 1;
            }
        }
        ### Tool/Program.cs
        namespace Tool;
        internal static class Program
        {
            private static void Main() { }
        }
        ### Tool/Zed.cs
        namespace Tool;
        internal static class Zed { public static int N => Lib.Api.Get(2); }
        ### Multi/Both.cs
        namespace Multi;
        public static class Both
        {
        #if FRESH
            public static int Q(int n) => n;
        #else
            public static int P(int n) => n;
        #endif
        }
        ### Multi/Shared.cs
        namespace Multi;
        public class Shared { public int S => 1; }
        ### MultiApp/UseBoth.cs
        namespace MultiApp;
        public static class UseBoth { public static int F() => Multi.Both.Q(1); public static int G(Multi.Shared shared) => shared.S; }
        """";
}
