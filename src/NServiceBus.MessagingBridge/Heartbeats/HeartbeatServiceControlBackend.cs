namespace NServiceBus;

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Performance.TimeToBeReceived;
using Routing;
using ServiceControl.Plugin.Heartbeat.Messages;
using Transport;

class HeartbeatServiceControlBackend(string destinationQueue, ReceiveAddresses? receiveAddresses)
{
    public Task Send(EndpointHeartbeat message, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher, CancellationToken cancellationToken = default) =>
        Send(Serialize(message), message, timeToBeReceived, dispatcher, cancellationToken);

    public Task Send(RegisterEndpointStartup message, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher, CancellationToken cancellationToken = default) =>
        Send(Serialize(message), message, timeToBeReceived, dispatcher, cancellationToken);

    static byte[] Serialize(EndpointHeartbeat message) => JsonSerializer.SerializeToUtf8Bytes(message, HeartbeatMessagesJsonContext.Default.EndpointHeartbeat);

    static byte[] Serialize(RegisterEndpointStartup message) => JsonSerializer.SerializeToUtf8Bytes(message, HeartbeatMessagesJsonContext.Default.RegisterEndpointStartup);

    Task Send(byte[] body, object message, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>
        {
            // Heartbeat messages are non-generic types, which have a full name.
            [Headers.EnclosedMessageTypes] = message.GetType().FullName!,
            [Headers.ContentType] = ContentTypes.Json,
            [Headers.MessageIntent] = sendIntent
        };

        if (receiveAddresses != null)
        {
            headers[Headers.ReplyToAddress] = receiveAddresses.MainReceiveAddress;
        }

        var outgoingMessage = new OutgoingMessage(Guid.NewGuid().ToString(), headers, body);
        var properties = new DispatchProperties
        {
            DiscardIfNotReceivedBefore = new DiscardIfNotReceivedBefore(timeToBeReceived)
        };
        var operation = new TransportOperation(outgoingMessage, new UnicastAddressTag(destinationQueue), properties);
        return dispatcher.Dispatch(new TransportOperations(operation), new TransportTransaction(), cancellationToken);
    }

    readonly string sendIntent = MessageIntent.Send.ToString();
}