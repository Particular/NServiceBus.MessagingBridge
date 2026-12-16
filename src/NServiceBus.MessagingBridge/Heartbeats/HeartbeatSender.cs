namespace NServiceBus;

using System;
using System.Threading;
using System.Threading.Tasks;
using Hosting;
using Microsoft.Extensions.Logging;
using ServiceControl.Plugin.Heartbeat.Messages;
using Transport;

class HeartbeatSender(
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
        logger.LogDebug("Start sending heartbeats every {Interval}", interval);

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
                logger.LogDebug(ex, "Operation canceled while stopping heartbeat sending.");
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Unable to send heartbeat to ServiceControl.");
            }
        }
    }

    async Task SendEndpointStartupMessageAndSwallowExceptions(DateTime startupTime, TimeSpan delay, bool retry, CancellationToken cancellationToken)
    {
        try
        {
            logger.LogDebug("Send endpoint startup message");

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
            logger.LogDebug(ex, "Operation canceled while stopping heartbeat sending.");
            return;
        }
        catch (Exception ex)
        {
            if (retry)
            {
                logger.LogWarning(ex, "Unable to register endpoint startup with ServiceControl. Going to reattempt registration after {RetryInterval}.", registrationRetryInterval);
                await SendEndpointStartupMessageAndSwallowExceptions(startupTime, registrationRetryInterval, false, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                logger.LogWarning(ex, "Unable to register endpoint startup with ServiceControl.");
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
}