namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public static class PortFolioBalancing
    {

        public static SecurityBooking LongBuyBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            UpdatePositionforBuy(booking, transaction);
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            booking.DirtyPrice = transaction.DirtyPrice;
            return booking;
        }

        public static SecurityBooking TopUpBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            UpdatePositionforBuy(booking, transaction);

            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            booking.DirtyPrice = transaction.DirtyPrice;
            return booking;
        }


        public static SecurityBooking OverBuyingTopUpBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            UpdatePositionforBuy(booking, transaction);
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            booking.DirtyPrice = transaction.DirtyPrice;

            return booking;
        }

        public static SecurityBooking ShortBuyBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            UpdatePositionforBuy(booking, transaction);
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

            return booking;

        }

        public static SecurityBooking LongSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            UpdatePositionforSell(booking, transaction);

            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);


            return booking;
        }

        public static SecurityBooking ShortSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            UpdatePositionforSell(booking, transaction);
            booking.AccruedInterest = transaction.AccruedInterest;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);


            booking.DirtyPrice = (booking.Consideration / booking.FaceValue) * 100;

            return booking;
        }

        public static SecurityBooking OverSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            UpdatePositionforSell(booking, transaction);
            booking.AccruedInterest = transaction.AccruedInterest;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

            booking.DirtyPrice = transaction.DirtyPrice;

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
                booking.Consideration = (booking.Consideration -transaction.Consideration);
                booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
                booking.Position = (booking.Position - transaction.FaceValue);
            }
        }

        private static void UpdatePositionforSell(SecurityBooking booking, SecurityTransaction transaction)
        {
            if (transaction.BookingType == BookingType.CouterParty)
            {
                booking.Consideration = (booking.Consideration - transaction.Consideration);
                booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
                booking.Position = (booking.Position - transaction.FaceValue);
            }
            else
            {
                booking.Consideration += (booking.Consideration+ transaction.Consideration);
                booking.FaceValue = (booking.Consideration + transaction.FaceValue);
                booking.Position = (booking.Consideration+ transaction.FaceValue);
            }
        }

    }
}
