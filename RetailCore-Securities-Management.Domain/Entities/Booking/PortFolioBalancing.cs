namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public static class PortFolioBalancing
    {

        public static SecurityBooking LongBuyBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforBuy(booking, transaction);
           
            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            //booking.DirtyPrice = transaction.DirtyPrice;
            return booking;
        }

        public static SecurityBooking TopUpBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforBuy(booking, transaction);

            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            //booking.DirtyPrice = transaction.DirtyPrice;

            return booking;
        }

        public static SecurityBooking OverBuyingTopUpBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforBuy(booking, transaction);


            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            //booking.DirtyPrice = transaction.DirtyPrice;

            return booking;
        }

        public static SecurityBooking ShortBuyBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforBuy(booking, transaction);

            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

            return booking;
        }

        public static SecurityBooking LongSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforSell(booking, transaction);

            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

            return booking;
        }

        public static SecurityBooking ShortSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforSell(booking, transaction);


            //booking.AccruedInterest = transaction.AccruedInterest;
            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

            //booking.DirtyPrice = (booking.Consideration / booking.FaceValue) * 100;

            return booking;
        }

        public static SecurityBooking OverSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            CalculateWeightedAveragePrice(booking, transaction);

            UpdatePositionforSell(booking, transaction);

            //booking.AccruedInterest = transaction.AccruedInterest;
            //booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

            //booking.DirtyPrice = transaction.DirtyPrice;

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

        private static void UpdatePositionforSell(SecurityBooking booking, SecurityTransaction transaction)
        {
            booking.Consideration = (booking.Consideration - transaction.Consideration);
            booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
            booking.Position = (booking.Position - transaction.FaceValue);

            //if (transaction.BookingType == BookingType.CouterParty)
            //{
            //    booking.Consideration = (booking.Consideration - transaction.Consideration);
            //    booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
            //    booking.Position = (booking.Position - transaction.FaceValue);
            //}
            //else
            //{

            //    booking.Consideration = (booking.Consideration + transaction.Consideration);
            //    booking.FaceValue = (booking.FaceValue + transaction.FaceValue);
            //    booking.Position = (booking.Position + transaction.FaceValue);
            //}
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

        public static void CalculateWeightedAveragePrice(SecurityBooking booking, SecurityTransaction tx)
        {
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
