namespace ServiceControl.Plugin.CustomChecks.Messages;

using System.Text.Json.Serialization;

[JsonSerializable(typeof(ReportCustomCheckResult))]
sealed partial class CustomCheckMessagesJsonContext : JsonSerializerContext;
