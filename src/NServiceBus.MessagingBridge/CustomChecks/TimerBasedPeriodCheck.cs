namespace NServiceBus;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

partial class TimerBasedPeriodicCheck(
        ICustomCheck check,
        IEnumerable<Func<
        ICustomCheck,
        CheckResult,
        CancellationToken,
        Task>> resultReporters,
        ILogger<TimerBasedPeriodicCheck> logger)
{
    CancellationTokenSource? stopTokenSource;

    public void Start()
    {
        stopTokenSource = new CancellationTokenSource();

        _ = RunAndSwallowExceptions(stopTokenSource.Token);
    }

    public Task Stop(CancellationToken cancellationToken = default)
    {
        stopTokenSource?.Cancel();

        return Task.CompletedTask;
    }

    async Task RunAndSwallowExceptions(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                try
                {
                    var result = await InvokeAndWrapFailure(check, cancellationToken).ConfigureAwait(false);

                    var sendMessageTasks = new List<Task>();

                    foreach (var resultReporter in resultReporters)
                    {
                        try
                        {
                            sendMessageTasks.Add(resultReporter(check, result, cancellationToken));
                        }
                        catch (Exception ex) when (!ex.IsCausedBy(cancellationToken))
                        {
                            LogReportFailed(logger, ex);
                        }
                    }

                    await Task.WhenAll(sendMessageTasks).ConfigureAwait(false);
                }
                catch (Exception ex) when (!ex.IsCausedBy(cancellationToken))
                {
                    LogCheckFailedRetryable(logger, ex);
                }

                if (!check.Interval.HasValue)
                {
                    break;
                }

                await Task.Delay(check.Interval.Value, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex.IsCausedBy(cancellationToken))
            {
                // private token, check is being stopped, log the exception in case the stack trace is ever needed for debugging
                LogStopCanceled(logger, ex);
                break;
            }
            catch (Exception ex)
            {
                LogCheckFailedNotRetryable(logger, ex);
                break;
            }
        }
    }

    async Task<CheckResult> InvokeAndWrapFailure(ICustomCheck check, CancellationToken cancellationToken)
    {
        try
        {
            return await check.PerformCheck(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ex.IsCausedBy(cancellationToken))
        {
            var checkType = check.GetType();
            LogCheckImplementationFailed(logger, ex, checkType);
            return CheckResult.Failed($"'{checkType}' implementation failed to run.");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to send periodic check to ServiceControl.")]
    static partial void LogReportFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Custom check failed but can be retried.")]
    static partial void LogCheckFailedRetryable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Operation canceled while stopping custom check.")]
    static partial void LogStopCanceled(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Custom check failed and cannot be retried.")]
    static partial void LogCheckFailedNotRetryable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "'{CustomCheckType}' implementation failed to run.")]
    static partial void LogCheckImplementationFailed(ILogger logger, Exception exception, Type customCheckType);
}