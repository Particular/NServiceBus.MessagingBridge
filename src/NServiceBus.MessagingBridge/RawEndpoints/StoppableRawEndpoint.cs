namespace NServiceBus.Raw
{
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;
    using Transport;

    class StoppableRawEndpoint : IStoppableRawEndpoint
    {
        public StoppableRawEndpoint(TransportInfrastructure transportInfrastructure, ILogger<StoppableRawEndpoint> logger)
        {
            this.transportInfrastructure = transportInfrastructure;
            this.logger = logger;
        }

        public async Task Stop(CancellationToken cancellationToken = default)
        {
            logger.LogInformation("Initiating shutdown.");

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
                logger.LogInformation("Shutdown complete.");
            }
        }

        readonly TransportInfrastructure transportInfrastructure;
        readonly ILogger<StoppableRawEndpoint> logger;
    }
}