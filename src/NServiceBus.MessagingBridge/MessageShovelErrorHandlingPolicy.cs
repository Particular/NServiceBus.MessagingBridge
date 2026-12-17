using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NServiceBus.Raw;
using NServiceBus.Transport;

partial class MessageShovelErrorHandlingPolicy : IErrorHandlingPolicy
{
    public MessageShovelErrorHandlingPolicy(ILogger<MessageShovelErrorHandlingPolicy> logger)
    {
        this.logger = logger;
    }

    public Task<ErrorHandleResult> OnError(
        IErrorHandlingPolicyContext handlingContext,
        IMessageDispatcher dispatcher,
        CancellationToken cancellationToken = default)
    {
        if (handlingContext.Error.ImmediateProcessingFailures < 3)
        {
            LogShovelFailedWillRetry(logger, handlingContext.Error.Exception);
            return Task.FromResult(ErrorHandleResult.RetryRequired);
        }

        LogShovelFailedMovingToErrorQueue(logger, handlingContext.Error.Exception, handlingContext.ErrorQueue);

        return handlingContext.MoveToErrorQueue(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message shovel operation failed and will be retried")]
    static partial void LogShovelFailedWillRetry(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message shovel operation failed, message will be moved to {ErrorQueue}")]
    static partial void LogShovelFailedMovingToErrorQueue(ILogger logger, Exception exception, string errorQueue);

    readonly ILogger<MessageShovelErrorHandlingPolicy> logger;
}