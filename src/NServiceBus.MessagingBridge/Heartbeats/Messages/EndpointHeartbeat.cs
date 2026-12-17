namespace ServiceControl.Plugin.Heartbeat.Messages;

using System;

class EndpointHeartbeat
{
    public DateTime ExecutedAt { get; set; }
    public required string EndpointName { get; set; }
    public Guid HostId { get; set; }
    public required string Host { get; set; }
}