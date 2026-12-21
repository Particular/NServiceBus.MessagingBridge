namespace NServiceBus;

using System;
using System.Threading;
using System.Threading.Tasks;
using Hosting;
using Microsoft.Extensions.Logging;
using ServiceControl.Plugin.Heartbeat.Messages;
using Transport;

partial class HeartbeatSender(
    IMessageDispatcher dispatcher,
    HostInformation hostInfo,
    HeartbeatServiceControlBackend backend,
    string endpointName,
    TimeSpan interval,
    TimeSpan timeToLive,
    ILogger<HeartbeatSender> logger) : IDisposable
{
    async Task SendHeartbeatsAndSwallowExceptions(CancellationToken cancellationToken)
    {
        LogStartSending(logger, interval);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);

                var message = new EndpointHeartbeat
                {
                    ExecutedAt = DateTime.UtcNow,
                    EndpointName = endpointName,
                    Host = hostInfo.DisplayName,
                    HostId = hostInfo.HostId
                };

                await backend.Send(message, timeToLive, dispatcher, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                // private token, sender is being stopped, log the exception in case the stack trace is ever needed for debugging
                LogStopCanceled(logger, ex);
                break;
            }
            catch (Exception ex)
            {
                LogHeartbeatFailed(logger, ex);
            }
        }
    }

    async Task SendEndpointStartupMessageAndSwallowExceptions(DateTime startupTime, TimeSpan delay, bool retry, CancellationToken cancellationToken)
    {
        try
        {
            LogSendingStartupMessage(logger);

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);

            var message = new RegisterEndpointStartup
            {
                HostId = hostInfo.HostId,
                Host = hostInfo.DisplayName,
                Endpoint = endpointName,
                HostDisplayName = hostInfo.DisplayName,
                HostProperties = hostInfo.Properties,
                StartedAt = startupTime,
            };

            await backend.Send(message, timeToLive, dispatcher, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            // private token, check is being stopped, log the exception in case the stack trace is ever needed for debugging
            LogStopCanceled(logger, ex);
            return;
        }
        catch (Exception ex)
        {
            if (retry)
            {
                LogStartupRegistrationFailedWillRetry(logger, ex, registrationRetryInterval);
                await SendEndpointStartupMessageAndSwallowExceptions(startupTime, registrationRetryInterval, false, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                LogStartupRegistrationFailed(logger, ex);
            }
        }
    }

    public Task Start(CancellationToken cancellationToken = default)
    {
        stoppingCancelationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _ = SendEndpointStartupMessageAndSwallowExceptions(DateTime.UtcNow, default, true, stoppingCancelationTokenSource.Token);

        _ = SendHeartbeatsAndSwallowExceptions(stoppingCancelationTokenSource.Token);

        return Task.CompletedTask;
    }

    public Task Stop(CancellationToken cancellationToken = default)
    {
        stoppingCancelationTokenSource!.Cancel();

        return Task.CompletedTask;
    }

    public void Dispose() => stoppingCancelationTokenSource!.Cancel();

    CancellationTokenSource? stoppingCancelationTokenSource;

    static readonly TimeSpan registrationRetryInterval = TimeSpan.FromMinutes(1);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Start sending heartbeats every {Interval}")]
    static partial void LogStartSending(ILogger logger, TimeSpan interval);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Operation canceled while stopping heartbeat sending.")]
    static partial void LogStopCanceled(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to send heartbeat to ServiceControl.")]
    static partial void LogHeartbeatFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Send endpoint startup message")]
    static partial void LogSendingStartupMessage(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to register endpoint startup with ServiceControl. Going to reattempt registration after {RetryInterval}.")]
    static partial void LogStartupRegistrationFailedWillRetry(ILogger logger, Exception exception, TimeSpan retryInterval);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to register endpoint startup with ServiceControl.")]
    static partial void LogStartupRegistrationFailed(ILogger logger, Exception exception);
}