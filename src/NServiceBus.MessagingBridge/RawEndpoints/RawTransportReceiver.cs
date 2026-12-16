namespace NServiceBus.Raw
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;
    using NServiceBus.Transport;

    partial class RawTransportReceiver
    {
        public RawTransportReceiver(
            IMessageReceiver pushMessages,
            IMessageDispatcher dispatcher,
            Func<MessageContext, IMessageDispatcher, CancellationToken, Task> onMessage,
            PushRuntimeSettings pushRuntimeSettings,
            RawEndpointErrorHandlingPolicy errorHandlingPolicy,
            ILogger<RawTransportReceiver> logger)
        {
            this.errorHandlingPolicy = errorHandlingPolicy;
            this.logger = logger;
            this.pushRuntimeSettings = pushRuntimeSettings;
            Receiver = pushMessages;
            this.onMessage = (ctx, ct) => onMessage(ctx, dispatcher, ct);
        }

        public readonly IMessageReceiver Receiver;

        public Task Init(CancellationToken cancellationToken = default) => Receiver.Initialize(pushRuntimeSettings, (ctx, ct) => onMessage(ctx, ct), (ctx, ct) => errorHandlingPolicy.OnError(ctx, ct), cancellationToken);

        public async Task Start(CancellationToken cancellationToken = default)
        {
            if (isStarted)
            {
                throw new InvalidOperationException("The transport is already started");
            }

            try
            {
                LogReceiverStarting(logger, Receiver.ReceiveAddress);

                await Receiver.StartReceive(cancellationToken).ConfigureAwait(false);

                isStarted = true;
            }
            catch (Exception ex) when (ex.IsCausedBy(cancellationToken))
            {
                throw;
            }
            catch
            {
                isStarted = false;
                await Receiver.StopReceive(cancellationToken).ConfigureAwait(false);
                throw;
            }
        }

        public async Task Stop(CancellationToken cancellationToken = default)
        {
            if (!isStarted)
            {
                return;
            }

            await Receiver.StopReceive(cancellationToken).ConfigureAwait(false);
            if (Receiver is IDisposable disposable)
            {
                disposable.Dispose();
            }
            isStarted = false;
        }

        bool isStarted;
        readonly RawEndpointErrorHandlingPolicy errorHandlingPolicy;
        readonly PushRuntimeSettings pushRuntimeSettings;
        readonly Func<MessageContext, CancellationToken, Task> onMessage;
        readonly ILogger<RawTransportReceiver> logger;

        [LoggerMessage(Level = LogLevel.Debug, Message = "Receiver is starting, listening to queue {ReceiveAddress}.")]
        static partial void LogReceiverStarting(ILogger logger, string receiveAddress);
    }
}