using System.Text.Json;
using System.Text.Json.Serialization;

namespace TerseSharp.Dashboard.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(OverviewReport))]
[JsonSerializable(typeof(CallPage))]
[JsonSerializable(typeof(CallDetail))]
[JsonSerializable(typeof(SessionList))]
[JsonSerializable(typeof(RepositoryList))]
[JsonSerializable(typeof(RepositoryDetail))]
[JsonSerializable(typeof(ProtectionReport))]
[JsonSerializable(typeof(SettingsReport))]
[JsonSerializable(typeof(DashboardSettings))]
[JsonSerializable(typeof(ClearRequest))]
[JsonSerializable(typeof(ClearResult))]
[JsonSerializable(typeof(ChangeNotice))]
[JsonSerializable(typeof(ApiFault))]
public sealed partial class DashboardJson : JsonSerializerContext;
