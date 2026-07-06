
namespace RetailCore_Securities_Management.Api.Cron
{
    /// <summary>
    /// Placeholder cron service for MTM background scheduling.
    /// Not yet wired to a schedule — EOD valuation is triggered via
    /// POST /eod/mark-to-market-revaluation or the diagnostics endpoint.
    /// </summary>
    public class M2MCronservice : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken)
            => Task.CompletedTask;
    }
}
