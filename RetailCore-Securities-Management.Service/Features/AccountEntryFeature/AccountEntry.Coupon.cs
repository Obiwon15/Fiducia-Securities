using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        public async Task Corporate_CouponPay(Guid bookingId,  AppUser user, decimal amount, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
           // var productInfo = accountingInfo.product;

            //var calc = _calculator.AllBondCalc(new()
            //{
            //    CleanPrice = bookingInfo.Price,
            //    FaceValue = bookingInfo.FaceValue,
            //    CouponRate = productInfo.CouponRate.Value,
            //    Interval = productInfo.CouponFrequency.Value,

            //    ValueDate = bookingInfo.ValueDate,
            //    MaturityDate = productInfo.MaturityDate,

            //}).Data;
            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Coupon payment corparate action for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
               
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = amount,
                debitNarration = $"Debit of Coupon receivable for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = amount,
                debitNarration = $"Coupon receivable for {bookingInfo.SecurityName} security"
            });




        }


        public async Task Customer_CouponPay(Guid bookingId, List<CustomerCouponPaymentList> paymentlist, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            // var productInfo = accountingInfo.product;

            //var calc = _calculator.AllBondCalc(new()
            //{
            //    CleanPrice = bookingInfo.Price,
            //    FaceValue = bookingInfo.FaceValue,
            //    CouponRate = productInfo.CouponRate.Value,
            //    Interval = productInfo.CouponFrequency.Value,

            //    ValueDate = bookingInfo.ValueDate,
            //    MaturityDate = productInfo.MaturityDate,

            //}).Data;

            decimal amount = paymentlist.Sum(c=>c.RedemptionAmount);
            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Coupon payment corparate action for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = amount,
                debitNarration = $"Debit of Coupon receivable for {bookingInfo.SecurityName} security"
            });

            foreach (var payment in paymentlist)
            {
                journal.AddCreditEntry(new()
                {
                     creditAccountNumber = payment.AccountNumber,
                     creditAmount = payment.RedemptionAmount,
                     creditNarration= $"Coupon payment {payment.CustomerName} ",
                });
            }




        }
    }
}
