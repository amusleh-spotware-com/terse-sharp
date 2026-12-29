using System.Collections.Frozen;
using System.Collections.Immutable;

namespace TerseSharp.Core;

internal static class PolicyBanPresets
{
    public const string Obsolete = "obsolete";

    private static readonly FrozenDictionary<string, string> Texts = new Dictionary<string, string>
    {
        ["syncOverAsync"] = """
            P:System.Threading.Tasks.Task`1.Result;await the task
            P:System.Threading.Tasks.ValueTask`1.Result;await the task
            M:System.Threading.Tasks.Task.Wait(*);await the task
            M:System.Threading.Tasks.Task.WaitAll(*);await Task.WhenAll
            M:System.Threading.Tasks.Task.WaitAny(*);await Task.WhenAny
            M:System.Runtime.CompilerServices.TaskAwaiter.GetResult(*);await the task
            M:System.Runtime.CompilerServices.TaskAwaiter`1.GetResult(*);await the task
            M:System.Runtime.CompilerServices.ValueTaskAwaiter.GetResult(*);await the task
            M:System.Runtime.CompilerServices.ValueTaskAwaiter`1.GetResult(*);await the task
            M:System.Runtime.CompilerServices.ConfiguredTaskAwaitable.ConfiguredTaskAwaiter.GetResult(*);await the task
            M:System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1.ConfiguredTaskAwaiter.GetResult(*);await the task
            M:System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter.GetResult(*);await the task
            M:System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable`1.ConfiguredValueTaskAwaiter.GetResult(*);await the task
            """,
        ["ambientClock"] = """
            P:System.DateTime.Now;ask an injected TimeProvider or clock for the time
            P:System.DateTime.UtcNow;ask an injected TimeProvider or clock for the time
            P:System.DateTime.Today;ask an injected TimeProvider or clock for the time
            P:System.DateTimeOffset.Now;ask an injected TimeProvider or clock for the time
            P:System.DateTimeOffset.UtcNow;ask an injected TimeProvider or clock for the time
            """,
        ["cultureTraps"] = """
            M:System.String.ToUpper;ToUpperInvariant, or pass the culture
            M:System.String.ToLower;ToLowerInvariant, or pass the culture
            M:System.Char.ToUpper(System.Char);char.ToUpperInvariant, or pass the culture
            M:System.Char.ToLower(System.Char);char.ToLowerInvariant, or pass the culture
            M:System.String.Compare(System.String,System.String);pass a StringComparison
            M:System.String.CompareTo(System.String);string.Compare with a StringComparison
            M:System.String.StartsWith(System.String);pass a StringComparison
            M:System.String.EndsWith(System.String);pass a StringComparison
            M:System.String.IndexOf(System.String);pass a StringComparison
            M:System.String.LastIndexOf(System.String);pass a StringComparison
            M:System.Double.Parse(System.String);pass the culture
            M:System.Single.Parse(System.String);pass the culture
            M:System.Decimal.Parse(System.String);pass the culture
            M:System.DateTime.Parse(System.String);pass the culture
            M:System.DateTimeOffset.Parse(System.String);pass the culture
            M:System.Convert.ToDouble(System.String);pass the culture
            M:System.Convert.ToDecimal(System.String);pass the culture
            M:System.Convert.ToDateTime(System.String);pass the culture
            """,
        ["legacyCollections"] = """
            T:System.Collections.ArrayList;List<T>
            T:System.Collections.Hashtable;Dictionary<TKey, TValue>
            T:System.Collections.Queue;Queue<T>
            T:System.Collections.Stack;Stack<T>
            T:System.Collections.SortedList;SortedList<TKey, TValue>
            T:System.Collections.CollectionBase;Collection<T>
            T:System.Collections.DictionaryBase;Dictionary<TKey, TValue>
            T:System.Collections.ReadOnlyCollectionBase;ReadOnlyCollection<T>
            T:System.Collections.Specialized.HybridDictionary;Dictionary<TKey, TValue>
            T:System.Collections.Specialized.ListDictionary;Dictionary<TKey, TValue>
            T:System.Collections.Specialized.OrderedDictionary;a List<T> beside a Dictionary<TKey, TValue>, or the generic OrderedDictionary
            T:System.Collections.Specialized.StringCollection;List<string>
            T:System.Collections.Specialized.StringDictionary;Dictionary<string, string>
            """,
        ["legacyNetworking"] = """
            T:System.Net.WebClient;HttpClient
            T:System.Net.WebRequest;HttpClient
            T:System.Net.HttpWebRequest;HttpClient
            T:System.Net.HttpWebResponse;HttpClient and HttpResponseMessage
            T:System.Net.FtpWebRequest;an FTP library that is maintained
            T:System.Net.ServicePoint;the settings of SocketsHttpHandler
            T:System.Net.ServicePointManager;the settings of SocketsHttpHandler
            T:System.Net.Mail.SmtpClient;a mail library that is maintained, such as MailKit
            """,
        ["legacyThreading"] = """
            M:System.Threading.Thread.#ctor(*);Task.Run
            M:System.Threading.Thread.Sleep(*);await Task.Delay
            M:System.Threading.Thread.Abort(*);cancel with a CancellationToken
            M:System.Threading.Thread.Suspend(*);wait on a SemaphoreSlim
            M:System.Threading.Thread.Resume(*);release a SemaphoreSlim
            M:System.Threading.Thread.VolatileRead(*);Volatile.Read
            M:System.Threading.Thread.VolatileWrite(*);Volatile.Write
            M:System.Threading.ThreadPool.QueueUserWorkItem(*);Task.Run
            M:System.Threading.ThreadPool.UnsafeQueueUserWorkItem(*);Task.Run
            T:System.Threading.ReaderWriterLock;ReaderWriterLockSlim
            T:System.ComponentModel.BackgroundWorker;Task.Run with IProgress<T>
            """,
        ["insecureSerialization"] = """
            T:System.Runtime.Serialization.Formatters.Binary.BinaryFormatter;System.Text.Json or DataContractSerializer
            T:System.Runtime.Serialization.Formatters.Soap.SoapFormatter;System.Text.Json or DataContractSerializer
            T:System.Runtime.Serialization.NetDataContractSerializer;DataContractSerializer
            T:System.Web.UI.LosFormatter;System.Text.Json or DataContractSerializer
            T:System.Web.UI.ObjectStateFormatter;System.Text.Json or DataContractSerializer
            T:System.Web.Script.Serialization.JavaScriptSerializer;System.Text.Json
            """,
        ["newtonsoftJson"] = "N:Newtonsoft.Json;System.Text.Json",
        ["weakCrypto"] = """
            T:System.Security.Cryptography.MD5;SHA256
            T:System.Security.Cryptography.MD5CryptoServiceProvider;SHA256
            T:System.Security.Cryptography.SHA1;SHA256
            T:System.Security.Cryptography.SHA1Managed;SHA256
            T:System.Security.Cryptography.SHA1CryptoServiceProvider;SHA256
            T:System.Security.Cryptography.HMACMD5;HMACSHA256
            T:System.Security.Cryptography.HMACSHA1;HMACSHA256
            T:System.Security.Cryptography.DES;AesGcm
            T:System.Security.Cryptography.DESCryptoServiceProvider;AesGcm
            T:System.Security.Cryptography.TripleDES;AesGcm
            T:System.Security.Cryptography.TripleDESCryptoServiceProvider;AesGcm
            T:System.Security.Cryptography.RC2;AesGcm
            T:System.Security.Cryptography.RC2CryptoServiceProvider;AesGcm
            T:System.Security.Cryptography.DSA;ECDsa
            F:System.Security.Cryptography.CipherMode.ECB;AesGcm, or CBC with an HMAC
            """,
        ["consoleOutput"] = """
            M:System.Console.Write(*);an injected logger or TextWriter
            M:System.Console.WriteLine(*);an injected logger or TextWriter
            M:System.Console.OpenStandardOutput(*);an injected Stream
            M:System.Console.OpenStandardError(*);an injected Stream
            P:System.Console.Out;an injected TextWriter
            P:System.Console.Error;an injected logger or TextWriter
            """,
        ["processControl"] = """
            M:System.Environment.Exit(*);return an exit code from Main, or stop the host
            M:System.Environment.FailFast(*);throw, and let the host end the process
            M:System.Windows.Forms.Application.Exit(*);close the main form
            M:System.Windows.Application.Shutdown(*);close the main window
            """,
        ["serviceLocator"] = """
            M:System.IServiceProvider.GetService(*);take the service as a constructor parameter
            M:Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService(*);take the service as a constructor parameter
            M:Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices(*);take the services as a constructor parameter
            M:Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService(*);take the service as a constructor parameter
            M:Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetKeyedService(*);take the service as a constructor parameter with [FromKeyedServices]
            M:Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetRequiredKeyedService(*);take the service as a constructor parameter with [FromKeyedServices]
            T:CommonServiceLocator.ServiceLocator;take the service as a constructor parameter
            T:Microsoft.Practices.ServiceLocation.ServiceLocator;take the service as a constructor parameter
            """,
        ["legacyData"] = """
            N:System.Data.SqlClient;Microsoft.Data.SqlClient
            N:System.Data.OracleClient;Oracle.ManagedDataAccess
            T:System.Data.DataSet;typed records
            T:System.Data.DataTable;a list of typed records
            T:System.Data.Linq.DataContext;Entity Framework Core
            """,
        ["deadTypes"] = """
            T:System.ApplicationException;an exception of your own that derives from Exception
            T:System.ICloneable;a copy method that says how deep the copy goes
            T:System.Security.SecureString;a credential the operating system holds
            T:System.Runtime.ConstrainedExecution.ReliabilityContractAttribute;nothing, modern .NET ignores it
            T:System.Security.Permissions.SecurityPermissionAttribute;nothing, modern .NET ignores it
            T:System.Runtime.Remoting.RemotingServices;gRPC, HTTP or a named pipe
            T:System.Runtime.Remoting.RemotingConfiguration;gRPC, HTTP or a named pipe
            """,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static FrozenSet<string> Names { get; } = Texts.Keys.Append(Obsolete).ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static ImmutableArray<BannedApi> Entries(string preset) =>
        Texts.TryGetValue(preset, out var text) ? BannedSymbolText.Parse(text, "bans.presets." + preset).Entries : [];
}
