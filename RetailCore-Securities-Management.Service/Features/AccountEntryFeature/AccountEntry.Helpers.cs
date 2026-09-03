using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        /// <summary>
        /// Builds the standard narration suffix appended to every GL journal entry narration.
        /// Format: " | {Book} - {TradeDate} {SettledDate} {B/S} {SecurityCode} {MaturityDate} {Counterparty}"
        /// Example: " | FVPL - 240426 300426 B FBNBOND 100528 CITI"
        /// </summary>
        /// <param name="b">The SecurityBooking instance for the trade.</param>
        /// <param name="buySell">"B" for buy transactions, "S" for sell transactions.</param>
        private static string Suf(SecurityBooking b, string buySell) =>
            $" | {b.Portfolio_Type_Category} - {b.TradeDate:ddMMyy} {b.ValueDate:ddMMyy} {buySell} {b.SecurityCode} {b.MaturityDate:ddMMyy} {b.CounterPartyName}";
    }
}
