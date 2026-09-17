using System.Runtime.CompilerServices;

// Expose internal helpers (e.g. SecurityBookingService.FormatTenor) to the unit-test assembly so pure
// calculation logic can be tested directly without going through the full endpoint plumbing.
[assembly: InternalsVisibleTo("RetailCore-Securities-Management.Tests")]
