namespace NServiceBus;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

class TimerBasedPeriodicCheck(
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
                            logger.LogWarning(ex, "Failed to send periodic check to ServiceControl.");
                        }
                    }

                    await Task.WhenAll(sendMessageTasks).ConfigureAwait(false);
                }
                catch (Exception ex) when (!ex.IsCausedBy(cancellationToken))
                {
                    logger.LogError(ex, "Custom check failed but can be retried.");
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
                logger.LogDebug(ex, "Operation canceled while stopping custom check.");
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Custom check failed and cannot be retried.");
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
            logger.LogError(ex, "'{CustomCheckType}' implementation failed to run.", checkType);
            return CheckResult.Failed($"'{checkType}' implementation failed to run.");
        }
    }
}