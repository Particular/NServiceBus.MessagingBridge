namespace ServiceControl.Plugin.Heartbeat.Messages;

using System.Text.Json.Serialization;

[JsonSerializable(typeof(EndpointHeartbeat))]
[JsonSerializable(typeof(RegisterEndpointStartup))]
sealed partial class HeartbeatMessagesJsonContext : JsonSerializerContext;
