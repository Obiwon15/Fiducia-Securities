using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public static class PortFolioBalancing
    {

        public static SecurityBooking LongBuyBalancing(this SecurityBooking booking, SecurityTransaction transaction )
        {
            booking.Consideration += transaction.Consideration;
            booking.FaceValue += transaction.FaceValue;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            booking.DirtyPrice = transaction.DirtyPrice;
            return booking;
        }

        public static SecurityBooking TopUpBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            booking.Consideration += transaction.Consideration;
            booking.FaceValue += transaction.FaceValue;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            booking.DirtyPrice = transaction.DirtyPrice;
            return booking;
        }

        public static SecurityBooking OverBuyingTopUpBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            booking.Consideration += transaction.Consideration;
            booking.FaceValue += transaction.FaceValue;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
            booking.DirtyPrice = transaction.DirtyPrice;
         
            return booking;
        }

        public static SecurityBooking ShortBuyBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            booking.Consideration += transaction.Consideration;
            booking.FaceValue += transaction.FaceValue;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
        
            return booking;
         
        }

        public static SecurityBooking LongSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {
            booking.Consideration -= transaction.Consideration;
            booking.FaceValue -= transaction.FaceValue;

            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
             
           
            return booking;
        }

        public static SecurityBooking ShortSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            booking.Consideration -= transaction.Consideration;
            booking.FaceValue -= transaction.FaceValue;
            booking.AccruedInterest = transaction.AccruedInterest;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);

           
            booking.DirtyPrice = (booking.Consideration / booking.FaceValue)*100;

            return booking;
        }

        public static SecurityBooking OverSellBalancing(this SecurityBooking booking, SecurityTransaction transaction)
        {

            booking.Consideration -= transaction.Consideration;
            booking.FaceValue -= transaction.FaceValue;
            booking.AccruedInterest = transaction.AccruedInterest;
            booking.Price = (transaction.DirtyPrice - transaction.AccruedInterest);
             
            booking.DirtyPrice = transaction.DirtyPrice;

            return booking;
        }
    }
}
