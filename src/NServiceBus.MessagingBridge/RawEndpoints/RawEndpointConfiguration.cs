namespace NServiceBus.Raw
{
    using System;
    using System.Diagnostics.CodeAnalysis;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;
    using NServiceBus.Transport;

    /// <summary>
    /// Configuration used to create a raw endpoint instance.
    /// </summary>
    class RawEndpointConfiguration
    {
        /// <summary>
        /// Creates a send-only raw endpoint config.
        /// </summary>
        public static RawEndpointConfiguration CreateSendOnly(
            string endpointName,
            TransportDefinition transportDefinition,
            ILoggerFactory loggerFactory)
            => new(endpointName, transportDefinition, loggerFactory, null, null);

        /// <summary>
        /// Creates a regular raw endpoint config.
        /// </summary>
        public static RawEndpointConfiguration Create(
            string endpointName,
            TransportDefinition transportDefinition,
            Func<MessageContext,
                IMessageDispatcher,
                CancellationToken, Task> onMessage,
            string poisonMessageQueue,
            ILoggerFactory loggerFactory) => new(endpointName, transportDefinition, loggerFactory, onMessage, poisonMessageQueue);

        RawEndpointConfiguration(
            string endpointName,
            TransportDefinition transportDefinition,
            ILoggerFactory loggerFactory,
            Func<MessageContext, IMessageDispatcher, CancellationToken, Task>? onMessage,
            string? poisonMessageQueue)
        {
            ValidateEndpointName(endpointName);

            EndpointName = endpointName;
            TransportDefinition = transportDefinition;
            LoggerFactory = loggerFactory;
            OnMessage = onMessage;
            PoisonMessageQueue = poisonMessageQueue;
            ErrorHandlingPolicy = new DefaultErrorHandlingPolicy(3);
            SendOnly = onMessage == null;
            PushRuntimeSettings = PushRuntimeSettings.Default;
            OnCriticalError = (_, __) => Task.CompletedTask;
            AdditionalQueues = Array.Empty<string>();
        }

        /// <summary>
        /// Instructs the endpoint to use a custom error handling policy.
        /// </summary>
        public void CustomErrorHandlingPolicy(IErrorHandlingPolicy customPolicy)
        {
            ArgumentNullException.ThrowIfNull(customPolicy);

            ErrorHandlingPolicy = customPolicy;
        }

        /// <summary>
        /// Instructs the endpoint to automatically create input queue, poison queue and optionally additional queues if they do not exist.
        /// </summary>
        public void AutoCreateQueues(string[]? additionalQueues = null)
        {
            SetupInfrastructure = true;

            if (additionalQueues != null)
            {
                AdditionalQueues = additionalQueues;
            }
        }

        /// <summary>
        /// Customizes the behavior should a critical error occur
        /// </summary>
        public void CriticalErrorAction(Func<ICriticalErrorContext, CancellationToken, Task> criticalErrorAction)
        {
            ArgumentNullException.ThrowIfNull(criticalErrorAction);

            OnCriticalError = criticalErrorAction;
        }

        /// <summary>
        /// Instructs the endpoint to not enable the pub/sub capabilities of the transport.
        /// </summary>
        public void DisablePublishAndSubscribe() => PublishAndSubscribeDisabled = true;

        /// <summary>
        /// Instructs the transport to limits the allowed concurrency when processing messages.
        /// </summary>
        /// <param name="maxConcurrency">The max concurrency allowed.</param>
        public void LimitMessageProcessingConcurrencyTo(int maxConcurrency)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency);

            PushRuntimeSettings = new PushRuntimeSettings(maxConcurrency);
        }

        /// <summary>
        /// Passes the service provider to the transport so it can resolve services it registered through <see cref="TransportDefinition.ConfigureServices"/>.
        /// </summary>
        public void UseServiceProvider(IServiceProvider serviceProvider)
        {
            ArgumentNullException.ThrowIfNull(serviceProvider);

            ServiceProvider = serviceProvider;
        }

        internal InitializableRawEndpoint Build() => new(this);

        static void ValidateEndpointName(string endpointName)
        {
            if (string.IsNullOrWhiteSpace(endpointName))
            {
                throw new ArgumentException("Endpoint name must not be empty", nameof(endpointName));
            }

            if (endpointName.Contains("@"))
            {
                throw new ArgumentException("Endpoint name must not contain an '@' character.", nameof(endpointName));
            }
        }

        [MemberNotNullWhen(false, nameof(OnMessage))]
        internal bool SendOnly { get; private set; }
        internal IErrorHandlingPolicy ErrorHandlingPolicy { get; private set; }
        internal Func<MessageContext, IMessageDispatcher, CancellationToken, Task>? OnMessage { get; private set; }
        internal string? PoisonMessageQueue { get; private set; }
        internal string EndpointName { get; private set; }
        internal TransportDefinition TransportDefinition { get; private set; }
        internal PushRuntimeSettings PushRuntimeSettings { get; private set; }
        internal bool SetupInfrastructure { get; private set; }
        internal string[] AdditionalQueues { get; private set; }
        internal bool PublishAndSubscribeDisabled { get; private set; }
        internal Func<ICriticalErrorContext, CancellationToken, Task> OnCriticalError { get; private set; }
        internal IServiceProvider? ServiceProvider { get; private set; }
        internal ILoggerFactory LoggerFactory { get; }
    }
}