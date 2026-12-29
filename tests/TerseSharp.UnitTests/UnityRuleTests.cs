using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UnityRuleTests
{
    private const string Usings = "using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks; using Unity.Collections; using Unity.Jobs; using UnityEngine;\n";
    private const string Fields = " List<int> all = new List<int>(); List<List<int>> kept = new List<List<int>>(); string label = \"\"; int score; bool dirty; Camera view; ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.Unity) { Others = UnityStubs.Files, Language = LanguageVersion.CSharp9 };

    [Theory]
    [InlineData("float start = Time.time;", "uses Time.time in the initializer of start, before Unity allows it", "move it to Awake")]
    [InlineData("int Roll { get; } = UnityEngine.Random.Range(0, 6);", "uses UnityEngine.Random.Range(0, 6) in the initializer of Roll, before Unity allows it", "move it to Awake")]
    [InlineData("Rigidbody body; Tank() { body = GetComponent<Rigidbody>(); }", "uses GetComponent<Rigidbody>() in the constructor of Tank, before Unity allows it", "move it to Awake")]
    [InlineData("bool Has(Rigidbody body) => body is { };", "body is { } skips Unity's destroyed check", "body != null")]
    [InlineData("bool Lost(Rigidbody body) => body is not { };", "body is not { } skips Unity's destroyed check", "body == null")]
    [InlineData("bool Has() => GetComponent<Rigidbody>() is { } body && body.position.x > 1;", "GetComponent<Rigidbody>() is { } body skips Unity's destroyed check", "var body = GetComponent<Rigidbody>(), then body != null")]
    [InlineData("Camera Pick(Camera first, Camera second) => first ?? second;", "first ?? second skips Unity's destroyed check", "first != null ? first : second")]
    [InlineData("T Pick<T>(T first, T second) where T : Component => first ?? second;", "first ?? second skips Unity's destroyed check", "first != null ? first : second")]
    [InlineData("Camera Pick(Camera second) => GetComponent<Camera>() ?? second;", "GetComponent<Camera>() ?? second skips Unity's destroyed check", "keep GetComponent<Camera>() in a local and choose with != null")]
    [InlineData("Task Save() => Task.Run(() => transform.position);", "uses transform inside Task.Run, off the main thread", "read it before Task.Run and pass the value in, or write it after the await")]
    [InlineData("async Task Load(Task work) { await work.ConfigureAwait(false); transform.position = Vector3.up; }", "uses transform after ConfigureAwait(false), which may leave the main thread", "await work without ConfigureAwait(false)")]
    [InlineData("async Task Load(Task work) { await work.ConfigureAwait(false); if (score > 1) { gameObject.SetActive(false); } } int score;", "uses gameObject after ConfigureAwait(false), which may leave the main thread", "await work without ConfigureAwait(false)")]
    [InlineData("async Task Run() { var wait = Awaitable.NextFrameAsync(destroyCancellationToken); await wait; await wait; }", "wait is awaited twice, and Unity reuses an Awaitable after the first await", "await wait once and keep its result, or start another Awaitable")]
    [InlineData("async Task Run() { await Awaitable.NextFrameAsync(); }", "Awaitable.NextFrameAsync goes on after this object is destroyed", "add the argument destroyCancellationToken")]
    [InlineData("async Task Run() { await Task.Delay(50); }", "Task.Delay goes on after this object is destroyed", "add the argument destroyCancellationToken")]
    [InlineData("[SerializeField] Dictionary<string, int> scores = new();", "[SerializeField] has no effect on Dictionary<string, int>, Unity does not serialize it", "serialize two lists, keys and values, and fill the dictionary in Awake")]
    [InlineData("[SerializeField] int[,] grid;", "[SerializeField] has no effect on int[,], Unity does not serialize it", "use a flat array and compute the index")]
    [InlineData("[SerializeField] List<int[]> rows;", "[SerializeField] has no effect on List<int[]>, Unity does not serialize it", "wrap the inner list in a [Serializable] class")]
    [InlineData("[SerializeField] int? best;", "[SerializeField] has no effect on int?, Unity does not serialize it", "keep the value and a bool that says it is set")]
    [InlineData("[SerializeField] IList<int> rows;", "[SerializeField] has no effect on IList<int>, Unity does not serialize it", "declare it as a List<T> or an array")]
    [InlineData("[SerializeField] Action done;", "[SerializeField] has no effect on Action, Unity does not serialize it", "use a UnityEvent")]
    [InlineData("[field: SerializeField] public DateTime Due { get; set; }", "[SerializeField] has no effect on DateTime, Unity does not serialize it", "store its Ticks in a long")]
    [InlineData("void FixedUpdate() { if (Input.GetKeyDown(KeyCode.Space)) { } }", "Input.GetKeyDown in FixedUpdate misses input, it is true for one frame only", "read Input.GetKeyDown(KeyCode.Space) in Update, keep it in a field and use the field here")]
    [InlineData("IEnumerator Run() { yield return null; } void Stop() => StopCoroutine(Run());", "StopCoroutine(Run()) stops a new Run, not the one that runs", "keep the Coroutine that StartCoroutine(Run()) returns in a field and pass that field")]
    public void Findings_ForAMemberUnityBreaks_SayHow(string member, string measured, string fix) => AssertFinding(Tank(member), measured, fix);

    [Theory]
    [InlineData("static int mask = LayerMask.GetMask(\"Water\");")]
    [InlineData("Func<float> clock = () => Time.time;")]
    [InlineData("float start; void Awake() { start = Time.time; }")]
    [InlineData("Vector3 up = Vector3.up;")]
    [InlineData("float Now => Time.time;")]
    [InlineData("Tank() { Debug.Log(nameof(transform)); }")]
    [InlineData("sealed class Clock { float start = Time.time; }")]
    [InlineData("bool Has(string text) => text is { };")]
    [InlineData("string Pick(string first, string second) => first ?? second;")]
    [InlineData("bool Has(Rigidbody body) => body != null;")]
    [InlineData("bool Is(Component part) => part is Rigidbody body && body != null;")]
    [InlineData("bool IsFar(Rigidbody body) => body is { position: { x: > 1 } };")]
    [InlineData("async Task Load(Task work) { await work.ConfigureAwait(false); await Awaitable.MainThreadAsync(); transform.position = Vector3.up; }")]
    [InlineData("async Task Load(Task work) { await work; transform.position = Vector3.up; }")]
    [InlineData("async Task Load(Task work) { transform.position = Vector3.up; await work.ConfigureAwait(false); }")]
    [InlineData("async Task Load(Task work, bool far) { if (far) { await work.ConfigureAwait(false); } transform.position = Vector3.up; }")]
    [InlineData("async Task Load() { var at = transform.position; await Task.Run(() => at.x); }")]
    [InlineData("Task Load() => Task.Run(async () => { await Awaitable.MainThreadAsync(); transform.position = Vector3.up; });")]
    [InlineData("Task Load(Action<Action> post) => Task.Run(() => post(() => transform.position = Vector3.up));")]
    [InlineData("async Task Run() { var wait = Awaitable.NextFrameAsync(destroyCancellationToken); await wait; }")]
    [InlineData("async Task Run() { var wait = Task.Delay(5, destroyCancellationToken); await wait; await wait; }")]
    [InlineData("async Task Run(bool far) { var wait = Awaitable.NextFrameAsync(destroyCancellationToken); if (far) { await wait; } else { await wait; } }")]
    [InlineData("async Task Run() { await Awaitable.NextFrameAsync(destroyCancellationToken); }")]
    [InlineData("async Task Run() { await Task.Delay(50); if (this == null) return; }")]
    [InlineData("async Task Run() { while (!destroyCancellationToken.IsCancellationRequested) await Awaitable.NextFrameAsync(); }")]
    [InlineData("static async Task Run() { await Task.Delay(50); }")]
    [InlineData("[SerializeField] List<int> rows;")]
    [InlineData("[SerializeField] Rigidbody[] bodies;")]
    [InlineData("[SerializeField] string title;")]
    [InlineData("[SerializeField, SerializeReference] IComparable order;")]
    [InlineData("Dictionary<string, int> scores = new();")]
    [InlineData("void Update() { if (Input.GetKeyDown(KeyCode.Space)) { } }")]
    [InlineData("void FixedUpdate() { if (Input.GetKey(KeyCode.Space)) { } }")]
    [InlineData("Coroutine running; void Stop() => StopCoroutine(running);")]
    [InlineData("IEnumerator routine; IEnumerator Kept() => routine; void Stop() => StopCoroutine(Kept());")]
    public void Findings_ForAMemberUnityAccepts_AreNone(string member) => AssertSilent(Tank(member));

    [Theory]
    [InlineData("void Update() { GameObject.Find(\"Boss\"); }", "GameObject.Find(\"Boss\") searches the scene on every Update", "call it once in Awake and keep the result in a field")]
    [InlineData("void LateUpdate() { view = Camera.main; }", "Camera.main is looked up on every LateUpdate", "keep it in a field, set in Awake and again when the camera changes")]
    [InlineData("void Update() { if (Camera.main != null) { } }", "Camera.main is looked up on every Update", "keep it in a field, set in Awake and again when the camera changes")]
    [InlineData("void Update() { score = all.Where(one => one > 3).Select(one => one + 1).Count(); }", "Where allocates on every Update", "loop over the source and fill a list kept in a field")]
    [InlineData("void Update() { score = (from one in all where one > 3 select one).Max(); }", "the LINQ query allocates on every Update", "loop over the source and fill a list kept in a field")]
    [InlineData("void Update() { label = \"Score \" + score + \" of \" + all.Count; }", "builds \"Score \" + score + \" of \" + all.Count on every Update", "build it only when a value in it changes, or append to a StringBuilder kept in a field")]
    [InlineData("void Update() { Debug.Log($\"{score} of {score + 1}\"); }", "builds $\"{score} of {score + 1}\" on every Update", "build it only when a value in it changes, or append to a StringBuilder kept in a field")]
    [InlineData("void FixedUpdate() { var found = new List<int>(); found.Add(1); }", "found is a new List<int> on every FixedUpdate", "keep it in a field and call Clear() here")]
    [InlineData("void Awake() { GetComponent<Rigidbody>(); } void FixedUpdate() { transform.rotation = default; }", "transform.rotation is written beside the Rigidbody, which then misses collisions", "call MoveRotation on the Rigidbody in FixedUpdate")]
    public void Findings_ForWorkOnEveryFrame_SayWhereItBelongs(string member, string measured, string fix) => AssertFinding(Tank(Fields + member), measured, fix);

    [Theory]
    [InlineData("void Awake() { GameObject.Find(\"Boss\"); }")]
    [InlineData("void Update() { if (Input.GetKey(KeyCode.Space)) { GameObject.Find(\"Boss\"); } }")]
    [InlineData("void Update() { if (!dirty) return; label = \"Score \" + score; }")]
    [InlineData("void Update() { view ??= Camera.main; }")]
    [InlineData("void Update() { label = dirty ? \"Score \" + score : label; }")]
    [InlineData("void Update() { Func<string> text = () => \"Score \" + score; }")]
    [InlineData("const string Unit = \"s\"; void Update() { label = \"in \" + Unit; }")]
    [InlineData("void Update() { score = score + 1; }")]
    [InlineData("void Update() { score = all.Count(); }")]
    [InlineData("void Update() { var path = new List<int>(); kept.Add(path); }")]
    [InlineData("void Update(int step) { GameObject.Find(\"Boss\"); }")]
    [InlineData("void Update() { transform.Find(\"Gun\"); }")]
    [InlineData("void Update() { transform.position = Vector3.up; }")]
    [InlineData("void Awake() { GetComponent<Rigidbody>().isKinematic = true; } void Update() { transform.position = Vector3.up; }")]
    [InlineData("void Start() { GetComponent<Rigidbody>(); transform.position = Vector3.up; }")]
    [InlineData("void Start() { GetComponent<Rigidbody>(); } void Update() { view.transform.position = Vector3.up; }")]
    [InlineData("sealed class Plain { void Update() { GameObject.Find(\"Boss\"); } }")]
    public void Findings_ForWorkThatRunsNowAndThen_AreNone(string member) => AssertSilent(Tank(Fields + member));

    [Theory]
    [InlineData("public class Table : ScriptableObject { int water = LayerMask.NameToLayer(\"Water\"); }", "uses LayerMask.NameToLayer(\"Water\") in the initializer of water, before Unity allows it", "move it to OnEnable")]
    [InlineData("public interface IShot { } public class Tank : MonoBehaviour { [SerializeField] IShot shot; }", "[SerializeField] has no effect on IShot, Unity does not serialize it", "use [SerializeReference] for a plain class, or declare a component type")]
    [InlineData("public struct Sum : IJob { public int[] values; public void Execute() { } }", "Sum.values is a managed int[], and a job struct holds no references", "declare it as NativeArray<int>")]
    [InlineData("public struct Sum : IJob { public List<int> rows; public void Execute() { } }", "Sum.rows is a managed List<int>, and a job struct holds no references", "copy what the job reads into value fields or a NativeArray")]
    [InlineData("public class Unit : MonoBehaviour { private void Awake() { enabled = true; } } public class Tank : Unit { private void Awake() { enabled = false; } }", "Tank.Awake hides Unit.Awake, which Unity then never calls", "make Unit.Awake protected virtual, override it and call base.Awake()")]
    [InlineData("public class Unit : MonoBehaviour { protected virtual void OnEnable() { enabled = true; } } public class Tank : Unit { private void OnEnable() { enabled = false; } }", "Tank.OnEnable hides Unit.OnEnable, which Unity then never calls", "write protected override and call base.OnEnable() first")]
    [InlineData("[RequireComponent(typeof(Rigidbody))] public class Tank : MonoBehaviour { void Update() { transform.position += Vector3.up; } }", "transform.position is written beside the Rigidbody, which then misses collisions", "call MovePosition on the Rigidbody in FixedUpdate")]
    public void Findings_ForATypeUnityBreaks_SayHow(string types, string measured, string fix) => AssertFinding(Usings + types, measured, fix);

    [Theory]
    [InlineData("public class Tank : MonoBehaviour, ISerializationCallbackReceiver { [SerializeField] Dictionary<string, int> scores; }")]
    [InlineData("public sealed class SerializeField : Attribute { } public class Tank { [global::SerializeField] Dictionary<string, int> scores; }")]
    [InlineData("public struct Sum : IJob { public NativeArray<int> values; static int[] cache; const string Name = \"a\"; public void Execute() { } }")]
    [InlineData("public interface IJobless { } public struct Sum : IJobless { public int[] values; }")]
    [InlineData("public class Unit : MonoBehaviour { protected virtual void Awake() { enabled = true; } } public class Tank : Unit { protected override void Awake() { base.Awake(); } }")]
    [InlineData("public class Unit : MonoBehaviour { protected void Awake() { enabled = true; } } public class Tank : Unit { private new void Awake() { base.Awake(); } }")]
    [InlineData("public class Unit : MonoBehaviour { private void Awake() { } } public class Tank : Unit { private void Awake() { enabled = false; } }")]
    [InlineData("public class Unit { private void Start() { Console.WriteLine(1); } } public class Tank : Unit { private void Start() { Console.WriteLine(2); } }")]
    public void Findings_ForATypeUnityAccepts_AreNone(string types) => AssertSilent(Usings + types);

    [Theory]
    [InlineData("Assets/Tank.cs", "using UnityEditor;\n", 1)]
    [InlineData("Assets/EditorHelp.cs", "using UnityEditor;\n", 1)]
    [InlineData("Assets/Tank.cs", "#define DEMO\n#if DEMO\nusing UnityEditor;\n#endif\n", 1)]
    [InlineData("Assets/Tank.cs", "#define UNITY_EDITOR\n#if UNITY_EDITOR\n#endif\nusing UnityEditor;\n", 1)]
    [InlineData("Assets/Tank.cs", "#define UNITY_EDITOR\n#if UNITY_EDITOR\nusing UnityEditor;\n#endif\n", 0)]
    [InlineData("Assets/Editor/Tank.cs", "using UnityEditor;\n", 0)]
    [InlineData("Assets/Tank.cs", "using UnityEngine;\n", 0)]
    public void Findings_ForAnEditorNamespace_FollowTheFolderAndTheSymbol(string path, string head, int expected)
    {
        var source = head + "public class Tank { }\n";

        Assert.Empty(Probe.Errors(source));
        Assert.Equal(
            Enumerable.Repeat("using UnityEditor outside #if UNITY_EDITOR breaks the player build", expected),
            (Probe with { Path = path }).Measured(source));
    }

    [Theory]
    [InlineData("void Update() { GameObject.Find(\"Boss\"); }", PolicyAction.Warn)]
    [InlineData("async Task Run() { await Task.Delay(50); }", PolicyAction.Warn)]
    [InlineData("bool Has(Rigidbody body) => body is { };", PolicyAction.Reject)]
    public void Findings_UnderAReject_KeepTheAdviceAtWarn(string member, PolicyAction expected) =>
        Assert.Equal(expected, Assert.Single((Probe with { Policy = """{"policy":{"groups":{"frameworks":"reject"}}}""" }).Findings(Tank(member))).Action);

    private static void AssertFinding(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Tank(string member) => Usings + "public class Tank : MonoBehaviour { " + member + " }\n";
}
