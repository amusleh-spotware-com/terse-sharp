using System.Collections.Immutable;

namespace TerseSharp.UnitTests;

internal static class TestLibraryStubs
{
    public const string Usings = "using System; using System.Collections.Generic; using System.IO; using System.Threading; using System.Threading.Tasks; using FluentAssertions; using Moq; ";

    public const string LibraryUsings = "using System; using System.Linq; using System.Threading; using System.Threading.Tasks; using FluentValidation; using Grpc.Net.Client; using Microsoft.Extensions.Logging; using Orleans; using Polly; ";

    public static ImmutableArray<string> Tests { get; } =
    [
        """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        namespace Xunit
        {
            public class FactAttribute : Attribute { public string? Skip { get; set; } }
            public class TheoryAttribute : FactAttribute { }
            public static class Assert
            {
                public static void Equal<T>(T expected, T actual) { }
                public static void Equal<T>(T expected, T actual, IEqualityComparer<T> comparer) { }
                public static void Same(object? expected, object? actual) { }
                public static void Null(object? value) { }
                public static void True(bool condition, string? message = null) { }
                public static void Fail(string message) { }
                public static Task<T> ThrowsAsync<T>(Func<Task> work) where T : System.Exception => throw new NotSupportedException();
            }
            public static class Record
            {
                public static System.Exception? Exception(Action work) => null;
                public static Task<System.Exception?> ExceptionAsync(Func<Task> work) => Task.FromResult<System.Exception?>(null);
            }
            public interface ITestOutputHelper { void WriteLine(string message); }
        }
        namespace NUnit.Framework
        {
            public class TestAttribute : Attribute { }
            public class TestCaseAttribute : Attribute { public TestCaseAttribute(object value) { } public object? ExpectedResult { get; set; } }
            public class TearDownAttribute : Attribute { }
            public static class Assert
            {
                public static void AreEqual(object? expected, object? actual) { }
                public static T? ThrowsAsync<T>(Func<Task> work) where T : Exception => null;
            }
        }
        namespace Microsoft.VisualStudio.TestTools.UnitTesting
        {
            public class TestMethodAttribute : Attribute { }
            public class ExpectedExceptionAttribute : Attribute { public ExpectedExceptionAttribute(Type type) { } }
            public static class Assert
            {
                public static void IsTrue(bool condition) { }
                public static void AreEqual<T>(T expected, T actual) { }
                public static Task<T> ThrowsExactlyAsync<T>(Func<Task> work) where T : Exception => throw new NotSupportedException();
            }
        }
        """,
        """
        using System;
        using System.Linq.Expressions;
        using System.Threading.Tasks;
        namespace FluentAssertions
        {
            public class ObjectAssertions { public void Be(object? expected) { } }
            public class ExceptionAssertions<T> { }
            public class AsyncAssertions { public Task<ExceptionAssertions<T>> ThrowAsync<T>() => Task.FromResult(new ExceptionAssertions<T>()); }
            public static class AssertionExtensions
            {
                public static ObjectAssertions Should(this object? value) => new ObjectAssertions();
                public static AsyncAssertions Should(this Func<Task> work) => new AsyncAssertions();
                public static Task<ExceptionAssertions<T>> WithMessage<T>(this Task<ExceptionAssertions<T>> thrown, string message) => thrown;
            }
        }
        namespace Moq
        {
            public enum MockBehavior { Loose, Strict }
            public interface ISetup { void Verifiable(); }
            public class Mock<T> where T : class
            {
                public Mock() { }
                public Mock(MockBehavior behavior) { }
                public T Object => throw new NotSupportedException();
                public ISetup Setup(Expression<Action<T>> call) => throw new NotSupportedException();
                public void Verify() { }
                public void Verify(Expression<Action<T>> call) { }
                public void VerifyAll() { }
            }
        }
        namespace Shop { public interface IStore { void Save(); } }
        """,
    ];

    public static ImmutableArray<string> Libraries { get; } =
    [
        """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        namespace Polly
        {
            public class PolicyBuilder { }
            public class PolicyResult<T> { }
            public class Policy
            {
                public static PolicyBuilder Handle<T>() where T : Exception => new PolicyBuilder();
                public void Execute(Action work) { }
                public T Execute<T>(Func<T> work) => work();
                public PolicyResult<T> ExecuteAndCapture<T>(Func<T> work) => new PolicyResult<T>();
            }
            public class AsyncPolicy { public Task ExecuteAsync(Func<Task> work) => work(); }
            public static class PolicySyntax
            {
                public static Policy Retry(this PolicyBuilder builder, int count) => new Policy();
                public static AsyncPolicy RetryAsync(this PolicyBuilder builder, int count) => new AsyncPolicy();
                public static Policy CircuitBreaker(this PolicyBuilder builder, int count, TimeSpan pause) => new Policy();
                public static AsyncPolicy CircuitBreakerAsync(this PolicyBuilder builder, int count, TimeSpan pause) => new AsyncPolicy();
            }
            public class ResiliencePipeline
            {
                public void Execute(Action work) { }
                public T Execute<T>(Func<T> work) => work();
            }
            public class ResiliencePipelineBuilder { public ResiliencePipeline Build() => new ResiliencePipeline(); }
            public static class PipelineSyntax
            {
                public static ResiliencePipelineBuilder AddRetry(this ResiliencePipelineBuilder builder) => builder;
                public static ResiliencePipelineBuilder AddCircuitBreaker(this ResiliencePipelineBuilder builder) => builder;
            }
        }
        namespace Polly.Utils.Pipeline { public sealed class Component { public Task Execute(Func<Task> work) => work(); } }
        namespace Orleans
        {
            public interface IGrain { }
            public interface IGrainBase { }
            public abstract class Grain : IGrainBase { }
        }
        namespace Grpc.Net.Client
        {
            public sealed class GrpcChannel : IDisposable
            {
                public static GrpcChannel ForAddress(string address) => new GrpcChannel();
                public void Dispose() { }
            }
        }
        namespace Shop { public sealed class Greeter { public Greeter(Grpc.Net.Client.GrpcChannel channel) { } public int Greet() => 4; } }
        namespace Microsoft.Extensions.Logging { public interface ILogger { IDisposable? BeginScope<T>(T state); void LogInformation(string message); } }
        """,
        """
        using System;
        using System.Linq.Expressions;
        using System.Threading;
        using System.Threading.Tasks;
        namespace FluentValidation
        {
            public enum ApplyConditionTo { AllValidators, CurrentValidator }
            public class ValidationResult { }
            public class ValidationContext<T> { }
            public interface IValidator<T> { ValidationResult Validate(T value); }
            public interface IRuleBuilder<T, P> { }
            public abstract class AbstractValidator<T> : IValidator<T>
            {
                public ValidationResult Validate(T value) => new ValidationResult();
                public ValidationResult Validate(ValidationContext<T> context) => new ValidationResult();
                public Task<ValidationResult> ValidateAsync(T value) => Task.FromResult(new ValidationResult());
                protected IRuleBuilder<T, P> RuleFor<P>(Expression<Func<T, P>> member) => throw new NotSupportedException();
                protected void RuleSet(string name, Action rules) { }
            }
            public static class RuleExtensions
            {
                public static IRuleBuilder<T, P> NotEmpty<T, P>(this IRuleBuilder<T, P> rule) => rule;
                public static IRuleBuilder<T, P> NotNull<T, P>(this IRuleBuilder<T, P> rule) => rule;
                public static IRuleBuilder<T, P> WithMessage<T, P>(this IRuleBuilder<T, P> rule, string text) => rule;
                public static IRuleBuilder<T, P> MustAsync<T, P>(this IRuleBuilder<T, P> rule, Func<P, CancellationToken, Task<bool>> test) => rule;
                public static IRuleBuilder<T, P> When<T, P>(this IRuleBuilder<T, P> rule, Func<T, bool> test, ApplyConditionTo scope = ApplyConditionTo.AllValidators) => rule;
            }
        }
        namespace Shop
        {
            public sealed class Order { public string Name { get; set; } = ""; public bool IsPaid { get; set; } public bool IsOpen { get; set; } }
        }
        """,
    ];

    public static string GrainTimers => "namespace Orleans { public static class GrainBaseExtensions { public static void RegisterGrainTimer(this IGrainBase grain, System.Func<System.Threading.Tasks.Task> work) { } } }";
}
