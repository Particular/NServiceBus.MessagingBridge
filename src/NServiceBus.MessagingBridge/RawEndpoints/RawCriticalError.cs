namespace NServiceBus.Raw
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;

    partial class RawCriticalError : CriticalError
    {
        public RawCriticalError(Func<ICriticalErrorContext, CancellationToken, Task>? onCriticalErrorAction, ILoggerFactory loggerFactory)
            : base(onCriticalErrorAction)
        {
            criticalErrorAction = onCriticalErrorAction;
            logger = loggerFactory.CreateLogger("NServiceBus");
        }

        public override void Raise(string errorMessage, Exception exception, CancellationToken cancellationToken = default)
        {
            //Intentionally don't call base.Raise
            ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
            ArgumentNullException.ThrowIfNull(exception);

            LogCriticalError(logger, exception, errorMessage);

            lock (endpointCriticalLock)
            {
                if (endpoint == null)
                {
                    criticalErrors.Add(new LatentCritical
                    {
                        Message = errorMessage,
                        Exception = exception
                    });
                    return;
                }
            }

            // don't await the criticalErrorAction in order to avoid deadlocks
            RaiseForEndpoint(errorMessage, exception, cancellationToken);
        }

        void RaiseForEndpoint(string errorMessage, Exception exception, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrEmpty(errorMessage);
            ArgumentNullException.ThrowIfNull(exception);

            _ = Task.Run(() =>
              {
                  var context = new CriticalErrorContext(async (_) =>
                  {
                      // RaiseForEndpoint runs only after SetEndpoint assigned the endpoint.
                      var stoppable = await endpoint!.StopReceiving(cancellationToken).ConfigureAwait(false);
                      await stoppable.Stop(cancellationToken).ConfigureAwait(false);
                  }, errorMessage, exception);
                  // Only StartableRawEndpoint calls SetEndpoint, and RawEndpointConfiguration always provides its action.
                  return criticalErrorAction!(context, cancellationToken);
              }, cancellationToken);
        }

        internal void SetEndpoint(IReceivingRawEndpoint endpointInstance, CancellationToken cancellationToken = default)
        {
            lock (endpointCriticalLock)
            {
                endpoint = endpointInstance;
                foreach (var latentCritical in criticalErrors)
                {
                    RaiseForEndpoint(latentCritical.Message, latentCritical.Exception, cancellationToken);
                }
                criticalErrors.Clear();
            }
        }

        IReceivingRawEndpoint? endpoint;

        readonly Func<CriticalErrorContext, CancellationToken, Task>? criticalErrorAction;
        readonly ILogger logger;

        [LoggerMessage(Level = LogLevel.Critical, Message = "{CriticalErrorMessage}")]
        static partial void LogCriticalError(ILogger logger, Exception exception, string criticalErrorMessage);
        readonly List<LatentCritical> criticalErrors = [];
        readonly object endpointCriticalLock = new object();

        class LatentCritical
        {
            public required string Message { get; init; }
            public required Exception Exception { get; init; }
        }
    }
}