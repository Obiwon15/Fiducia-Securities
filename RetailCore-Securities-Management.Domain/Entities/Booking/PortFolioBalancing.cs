namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public static class PortFolioBalancing
    {
        public static SecurityBooking porfolioUpdateForBuy(this SecurityBooking booking, SecurityTransaction transaction)
        {
            UpdatePositionforBuy(booking, transaction);

            CalculateWeightedAveragePrice(booking, transaction);

            return booking;
        }

        public static SecurityBooking porfolioUpdateForSell(this SecurityBooking booking, SecurityTransaction tx)
        {

            booking.Consideration = (booking.Consideration - tx.Consideration);
            booking.FaceValue = (booking.FaceValue - tx.FaceValue);
            booking.Position = (booking.Position - tx.FaceValue);
            booking.Premium = (booking.Premium - tx.Premium);
            booking.Discount = (booking.Discount - tx.Discount);

            booking.BookValue = booking.FaceValue + booking.Premium - booking.Discount; 
            booking.Discount_Premium = booking.Premium - booking.Discount;

            return booking;

            //UpdatePositionforSell(booking, tx);

            //no weightd average calculation for sell
            //CalculateWeightedAveragePrice(booking, transaction);
        }

        public static SecurityBooking porfolioUpdateForShortSale(this SecurityBooking booking, SecurityTransaction tx)
        {
            booking.FaceValue = -tx.FaceValue;
            booking.Position = -tx.FaceValue;
            booking.Premium = 0;          // No premium for shorts
            booking.Discount = 0;         // No discount for shorts
            booking.Discount_Premium = 0;
            booking.BookValue = 0;        // No cost basis for shorts
            booking.WeightedAverage = 0;  // No WA for shorts
            booking.Consideration = -tx.Consideration;
            return booking;
        }

        private static void UpdatePositionforBuy(SecurityBooking booking, SecurityTransaction transaction)
        {
            if (transaction.BookingType == BookingType.CouterParty)
            {
                booking.Consideration =(booking.Consideration + transaction.Consideration);
                booking.FaceValue = (booking.FaceValue + transaction.FaceValue);
                booking.Position = (booking.Position + transaction.FaceValue);
            }
            else
            {
                booking.Consideration = (booking.Consideration - transaction.Consideration);
                booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
                booking.Position = (booking.Position - transaction.FaceValue);
            }
        }

        //private static void UpdatePositionforSell(SecurityBooking booking, SecurityTransaction tx)
        //{
        //    booking.Consideration = (booking.Consideration - tx.Consideration);
        //    booking.FaceValue = (booking.FaceValue - tx.FaceValue);
        //    booking.Position = (booking.Position - tx.FaceValue);
        //    booking.Premium = (booking.Premium - tx.Premium);
        //    booking.Discount = (booking.Discount - tx.Discount);
        //    booking.BookValue = tx.FaceValue + (booking.Premium - booking.Discount);  
        //    //Book Value = FV + Premium − Discount
        //    //if (transaction.BookingType == BookingType.CouterParty)
        //    //{
        //    //    booking.Consideration = (booking.Consideration - transaction.Consideration);
        //    //    booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
        //    //    booking.Position = (booking.Position - transaction.FaceValue);
        //    //}
        //    //else
        //    //{

        //    //    booking.Consideration = (booking.Consideration + transaction.Consideration);
        //    //    booking.FaceValue = (booking.FaceValue + transaction.FaceValue);
        //    //    booking.Position = (booking.Position + transaction.FaceValue);
        //    //}
        //}

        public static void CalculateWeightedAveragePrice(SecurityBooking booking, SecurityTransaction tx)
        {
            decimal bookedValue = 0m;
            var cleanValue = tx.FaceValue * (tx.Price / 100m);

            if (tx.Price == 100)
            {
              bookedValue = tx.FaceValue;
            }

            else if (tx.Price > 100)
            {
                bookedValue = tx.FaceValue + (cleanValue - tx.FaceValue);
                booking.Premium = cleanValue - tx.FaceValue;
            }

            else if (tx.Price < 100)
            {
                bookedValue = tx.FaceValue + (tx.FaceValue - cleanValue);
                booking.Discount = tx.FaceValue - cleanValue;
            }

            var newBookValue = booking.BookValue + cleanValue;
            var weightedAverage = (booking.BookValue + bookedValue) / (booking.FaceValue);

            booking.BookValue = newBookValue;
            //booking.WeightedAverage = weightedAverage;
            booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100;
            tx.BookValue = bookedValue;



            var totalConsideration =
                (booking?.Consideration ?? 0m) +
                (tx?.Consideration ?? 0m);

            var totalFaceValue =
                (booking?.FaceValue ?? 0m) +
                (tx?.FaceValue ?? 0m);

            var totalAccruedInterest =
                (booking?.AccruedInterest ?? 0m) +
                (tx?.AccruedInterest ?? 0m);

            if (totalFaceValue <= 0)
                return;

            // ✅ Book value (amortised cost basis)
            var bookValue = totalConsideration - totalAccruedInterest;

            // ✅ Weighted Average Dirty Price
            var weightedDirtyPrice = (totalConsideration / totalFaceValue) * 100m;

            // ✅ Weighted Average Clean Price
            var weightedCleanPrice = (bookValue / totalFaceValue) * 100m;

            booking.DirtyPrice = Math.Round(weightedDirtyPrice, 6);
            booking.AccruedInterest = Math.Round(totalAccruedInterest, 2);
            booking.Price = Math.Round(weightedCleanPrice, 6);
        }
    }
}


//public static void CalculateWeightedAveragePrice(SecurityBooking booking, SecurityTransaction securityTransaction)
//{
//    var totalConsideration = (booking?.Consideration ?? 0m) + (securityTransaction?.Consideration ?? 0m);
//    var totalFaceValue = (booking?.FaceValue ?? 0m) + (securityTransaction?.FaceValue ?? 0m);

//    if (totalFaceValue <= 0)
//        return;

//    // Weighted Average Dirty Price
//    var weightedDirtyPrice = (totalConsideration / totalFaceValue) * 100;

//    // Accrued interest comes from the latest purchase
//    var accruedInterest = securityTransaction?.AccruedInterest ?? 0m;

//    // Weighted Clean Price
//    var weightedPrice = weightedDirtyPrice - accruedInterest;

//    // Update Booking
//    booking.DirtyPrice = Math.Round(weightedDirtyPrice,2);
//    booking.AccruedInterest = Math.Round(accruedInterest, 2);
//    booking.Price = Math.Round(weightedPrice,2);
//}