namespace ServiceControl.Plugin.Heartbeat.Messages;

using System;
using System.Collections.Generic;

class RegisterEndpointStartup
{
    public Guid HostId { get; set; }
    public required string Endpoint { get; set; }
    public DateTime StartedAt { get; set; }
    public required Dictionary<string, string> HostProperties { get; set; }
    public required string HostDisplayName { get; set; }
    public required string Host { get; set; }
}