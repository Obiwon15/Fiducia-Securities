using RetailCore_Securities_Management.Domain.Entities.Booking;
using System.Xml.Linq;
using System.Xml.XPath;

namespace RetailCore_Securities_Management.Service.Util;

public static class SettlementNarrationHelper
{
    public static string GenerateSettlementNarration(SecurityTransaction transaction)
    {
        var doc = new XDocument(
            new XElement("SettleInstr",
                new XElement("SettleInstrId", transaction.TransactionId),
                new XElement("TradDt", transaction.TradeDate.ToString("yyyy-MM-dd")),
                new XElement("FincInstr",
                    new XElement("Id", transaction.SecurityCode),
                    new XElement("Nm", transaction.SecurityName)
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
                        new XElement("Nm", transaction.BankInternalAccount)
                    )
                )
            )
        );

        return doc.ToString(SaveOptions.DisableFormatting);
    }

    public static bool IsValidSettlementNarration(string narration)
    {
        if (string.IsNullOrWhiteSpace(narration))
            return false;

        try
        {
            var doc = XDocument.Parse(narration);
            var root = doc.Root;

            if (root?.Name != "SettleInstr")
                return false;

            // Validate required elements
            var requiredElements = new[]
            {
            "SettleInstrId",
            "TradDt",
            "FincInstr/Id",
            "FincInstr/Nm",
            "TradgPty/PtyId",
            "SttlmTm/Prc/Val",
            "SttlmTm/Val",
            "SttlmTm/AccrdIntAmt/Amt",
            "SttlmAgt/FinInstnId/Nm"
        };

            return requiredElements.All(element =>
                !string.IsNullOrEmpty(root.XPathSelectElement(element)?.Value));
        }
        catch
        {
            return false;
        }
    }

    private static string GetCounterpartyName(SecurityTransaction transaction)
    {
        return transaction.BookingTransactionType == BookingTransactionType.Buy
            ? transaction.BuyCounterParty
            : transaction.SellCounterParty;
    }
}
