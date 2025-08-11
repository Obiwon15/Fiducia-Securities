using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public interface IDiscountAccountEntry
    {
        Task LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model);
        Task Fvoci_LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model);
        Task Amortised_Buy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model);
    }
}
