using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Snapshot_Freeze_Job.Services;

/// <summary>
/// Snapshot & Freeze Engine — the final EOD control gate.
/// Runs last, after EIR Recompute, Interest Engine, Coupon Payment Processing,
/// Valuation Engine, OCI Recycling, Impairment (not yet built), and Maturity Processing.
/// Performs no financial calculations — validates completeness/balance of everything
/// upstream, records the official end-of-day position, then locks the business date.
/// </summary>
public interface ISnapshotFreezeService
{
    Task ProcessAsync(EocRequestModel model);
}
