using System.Collections.Immutable;

namespace TerseSharp.UnitTests;

internal static class UnityStubs
{
    public static ImmutableArray<string> Files { get; } =
    [
        """
        using System;
        using System.Collections;
        using System.Threading;
        namespace UnityEngine
        {
            public class Object
            {
                public string name { get; set; } = "";
                public static bool operator ==(Object? left, Object? right) => ReferenceEquals(left, right);
                public static bool operator !=(Object? left, Object? right) => !ReferenceEquals(left, right);
                public override bool Equals(object? other) => ReferenceEquals(this, other);
                public override int GetHashCode() => 0;
            }
            public class Component : Object
            {
                public Transform transform => throw new NotSupportedException();
                public GameObject gameObject => throw new NotSupportedException();
                public T GetComponent<T>() => throw new NotSupportedException();
            }
            public class Behaviour : Component { public bool enabled { get; set; } }
            public class MonoBehaviour : Behaviour
            {
                public CancellationToken destroyCancellationToken => default;
                public Coroutine StartCoroutine(IEnumerator routine) => new Coroutine();
                public void StopCoroutine(IEnumerator routine) { }
                public void StopCoroutine(Coroutine routine) { }
            }
            public class ScriptableObject : Object { }
            public sealed class Coroutine { }
            public sealed class GameObject : Object
            {
                public static GameObject Find(string name) => new GameObject();
                public void SetActive(bool value) { }
            }
            public class Transform : Component
            {
                public Vector3 position { get; set; }
                public Quaternion rotation { get; set; }
                public Transform Find(string name) => this;
            }
            public class Rigidbody : Component
            {
                public Vector3 position { get; set; }
                public bool isKinematic { get; set; }
            }
            public sealed class Camera : Behaviour { public static Camera main => new Camera(); }
            public struct Vector3
            {
                public float x;
                public static Vector3 up => default;
                public static Vector3 operator +(Vector3 left, Vector3 right) => left;
            }
            public struct Quaternion { }
            public struct LayerMask
            {
                public static int NameToLayer(string name) => 0;
                public static int GetMask(params string[] names) => 0;
            }
            public enum KeyCode { Space }
            public static class Input
            {
                public static bool GetKeyDown(KeyCode key) => false;
                public static bool GetKey(KeyCode key) => false;
            }
            public static class Time { public static float time => 0; }
            public static class Random { public static int Range(int low, int high) => low; }
            public static class Debug { public static void Log(object message) { } }
            public sealed class SerializeField : Attribute { }
            public sealed class SerializeReference : Attribute { }
            public sealed class RequireComponent : Attribute { public RequireComponent(Type type) { } }
            public interface ISerializationCallbackReceiver { }
        }
        """,
        """
        using System;
        using System.Runtime.CompilerServices;
        using System.Threading;
        namespace UnityEngine
        {
            public class Awaitable
            {
                public static Awaitable NextFrameAsync(CancellationToken cancellationToken = default) => new Awaitable();
                public static Awaitable MainThreadAsync() => new Awaitable();
                public Awaiter GetAwaiter() => default;
                public struct Awaiter : INotifyCompletion
                {
                    public bool IsCompleted => true;
                    public void GetResult() { }
                    public void OnCompleted(Action continuation) { }
                }
            }
        }
        """,
        "namespace Unity.Jobs { public interface IJob { void Execute(); } }",
        "namespace Unity.Collections { public struct NativeArray<T> where T : struct { public int Length => 0; } }",
        "namespace UnityEditor { public class Editor { } }",
    ];
}
