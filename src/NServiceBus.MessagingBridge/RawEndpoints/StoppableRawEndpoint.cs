namespace NServiceBus.Raw
{
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;
    using Transport;

    partial class StoppableRawEndpoint : IStoppableRawEndpoint
    {
        public StoppableRawEndpoint(TransportInfrastructure transportInfrastructure, ILogger<StoppableRawEndpoint> logger)
        {
            this.transportInfrastructure = transportInfrastructure;
            this.logger = logger;
        }

        public async Task Stop(CancellationToken cancellationToken = default)
        {
            LogInitiatingShutdown(logger);

            try
            {
                await transportInfrastructure.Shutdown(cancellationToken).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                //Ignore when shutting down
            }
            finally
            {
                LogShutdownComplete(logger);
            }
        }

        readonly TransportInfrastructure transportInfrastructure;
        readonly ILogger<StoppableRawEndpoint> logger;

        [LoggerMessage(Level = LogLevel.Information, Message = "Initiating shutdown.")]
        static partial void LogInitiatingShutdown(ILogger logger);

        [LoggerMessage(Level = LogLevel.Information, Message = "Shutdown complete.")]
        static partial void LogShutdownComplete(ILogger logger);
    }
}