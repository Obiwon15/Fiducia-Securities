using System.Xml.Linq;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public static class SecurityTransactionExtensions
    {
        /// <summary>
        /// Sets the structured settlement narration for a security transaction
        /// </summary>
        /// <param name="transaction">The security transaction to update</param>
        /// <returns>The transaction instance for method chaining</returns>
        public static SecurityTransaction SetSettlementNarration(this SecurityTransaction transaction)
        {
            if (transaction == null)
                throw new ArgumentNullException(nameof(transaction));

            var doc = new XDocument(
                new XElement("SettleInstr",
                    new XElement("SettleInstrId", transaction.TransactionId ?? string.Empty),
                    new XElement("TradDt", transaction.TradeDate.ToString("yyyy-MM-dd")),
                    new XElement("FincInstr",
                        new XElement("Id", transaction.SecurityCode ?? string.Empty),
                        new XElement("Nm", transaction.SecurityName ?? string.Empty)
                    ),
                    new XElement("TradgPty",
                        new XElement("PtyId", GetCounterpartyName(transaction))
                    ),
                    new XElement("SttlmTm",
                        new XElement("Prc",
                            new XElement("Val", transaction.Price.ToString("F2"))
                        ),
                        new XElement("Val", transaction.FaceValue.ToString("F2")),
                        new XElement("AccrdIntAmt",
                            new XElement("Amt", transaction.AccruedInterest.ToString("F2"))
                        )
                    ),
                    new XElement("SttlmAgt",
                        new XElement("FinInstnId",
                            new XElement("Nm", transaction.BankInternalAccount ?? string.Empty)
                        )
                    )
                )
            );
            transaction.Narration = doc.ToString(SaveOptions.DisableFormatting);
            return transaction;
        }

        private static string GetCounterpartyName(SecurityTransaction transaction)
        {
            return transaction.BookingTransactionType == BookingTransactionType.Buy
                ? transaction.BuyCounterParty ?? string.Empty
                : transaction.SellCounterParty ?? string.Empty;
        }
    }
}