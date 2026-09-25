using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public static class PortFolioBalancing
    {
        public static SecurityBooking porfolioUpdateForBuy(this SecurityBooking booking, SecurityTransaction transaction)
        {
            UpdatePositionforBuy(booking, transaction);

            CalculateWeightedAveragePrice(booking, transaction);

            // This runs only for a SETTLED buy (every caller guards on !IsFutureTransaction), so the
            // holding now has settled quantity in FaceValue. Mark the booking Settled — otherwise, when
            // a settled lot lands on a position that already holds a PENDING lot (consolidation), the
            // booking would stay UnSettled and its settled FaceValue would be treated as not-settled by
            // both the face-value read helpers (SettledFaceOf) and EOD eligibility (FaceValue > 0 &&
            // SettlementStatus == Settled). The pending quantity remains tracked in UnsettledFaceValue.
            booking.SettlementStatus = SettlementStatus.Settled;

            return booking;
        }

        public static SecurityBooking porfolioUpdateForSell(this SecurityBooking booking, SecurityTransaction tx)
        {
            // SEC-275/276: pre-sell face, used below to shrink the unrealized (MTM) fields pro-rata.
            var originalFaceValue = booking.FaceValue;

            booking.Consideration = (booking.Consideration - tx.Consideration);
            booking.FaceValue = (booking.FaceValue - tx.FaceValue);
            booking.Position = (booking.Position - tx.FaceValue);
            booking.Premium = (booking.Premium - tx.Premium);
            booking.Discount = (booking.Discount - tx.Discount);

            if (booking.FaceValue == 0)
            {
                // Long fully closed. No cost basis remains, so the amortized-cost fields MUST zeroise.
                // Subtracting the sell's own Premium/Discount (priced at execution, not at cost)
                // otherwise leaves a residual that strands a non-zero BookValue on a flat position.
                // Applies to every portfolio category (FVPL/FVOCI/HTM); realised P&L was already posted
                // by the sell journal before this update.
                //
                // Deliberately == 0, not <= 0: a caller must NEVER hand this method a transaction whose
                // FaceValue exceeds the position it is closing. A sale that crosses from long into short
                // is a DIFFERENT outcome (a new short position, not a closed one) and must be split by the
                // caller before reaching here — close the long with a transaction sized to exactly this
                // FaceValue (landing in this branch), then open/extend the short via
                // porfolioUpdateForShortSale / porfolioUpdateForExtendShort (mirrors
                // SecurityBookingRequestService.ProcessSellTransaction's SCENARIO 3 split). Tightening
                // this to == 0 is defense-in-depth: if a caller bug ever lets a crossing transaction
                // through anyway, this now falls into the pro-rata branch below (still wrong, since it
                // divides by a value it wasn't designed for) instead of silently reporting the position as
                // cleanly closed with the short's real WeightedAverage/Consideration wiped to 0.
                booking.Premium = 0;
                booking.Discount = 0;
                booking.Discount_Premium = 0;
                booking.BookValue = 0;
                booking.WeightedAverage = 0;
                // SEC-214: line 26 only nets the sell's consideration, which leaves a residual on a sale
                // priced away from cost. A flat position holds NO consideration, so zero it — the overview
                // holdings filter treats FaceValue/BookValue/Consideration all-zero as fully closed.
                booking.Consideration = 0;

                // SEC-275/276: a fully-closed position carries no unrealized — the gain/loss was realized
                // by the sell journal. (FVOCI OciReserve is settled by the OCI Recycling job, not here.)
                booking.Mtm_Adjustment_Amount = 0;
                booking.UnrealisedGainLoss = 0;
            }
            else
            {
                booking.BookValue = booking.FaceValue + booking.Premium - booking.Discount;
                booking.Discount_Premium = booking.Premium - booking.Discount;
                booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100;

                // SEC-275/276: realizing part of the position realizes part of the unrealized gain/loss,
                // so the remaining unrealized (MTM) — what the overview's Unrealized P&L/OCI sums — shrinks
                // pro-rata to the remaining face. The next EOD MTM run recomputes it exactly. FVOCI
                // OciReserve is reduced by the OCI Recycling job (not here) to avoid double-counting the
                // recycled portion.
                if (originalFaceValue > 0)
                {
                    var remainingFraction = booking.FaceValue / originalFaceValue;
                    booking.Mtm_Adjustment_Amount *= remainingFraction;
                    booking.UnrealisedGainLoss *= remainingFraction;
                }
            }

            return booking;
        }

        //public static SecurityBooking porfolioUpdateForSell(this SecurityBooking booking, SecurityTransaction tx)
        //{
        //    booking.Consideration = (booking.Consideration - tx.Consideration);
        //    booking.FaceValue = (booking.FaceValue - tx.FaceValue);
        //    booking.Position = (booking.Position - tx.FaceValue);
        //    booking.Premium = (booking.Premium - tx.Premium);
        //    booking.Discount = (booking.Discount - tx.Discount);

        //    booking.BookValue = booking.FaceValue + booking.Premium - booking.Discount;
        //    booking.Discount_Premium = booking.Premium - booking.Discount;

        //    //booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100;

        //    //CalculateWeightedAveragePrice(booking, tx);

        //    if (booking.FaceValue > 0)
        //        booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100;
        //    else
        //        booking.WeightedAverage = 0;

        //    return booking;

        //    //UpdatePositionforSell(booking, tx);

        //    //no weightd average calculation for sell
        //}

        public static SecurityBooking porfolioUpdateForShortSale(this SecurityBooking booking, SecurityTransaction tx)
        {
            booking.FaceValue = -tx.FaceValue;
            booking.Position = -tx.FaceValue;
            booking.Premium = 0;          // No premium for shorts
            booking.Discount = 0;         // No discount for shorts
            booking.Discount_Premium = 0;
            // A short DOES carry a weighted-average SALE price (its clean sale price). Per the FVPL PRD,
            // the "no weighted average applies to shorts" rule was struck out — shorts are now averaged
            // like longs (face-weighted clean price), but still never carry premium/discount.
            booking.WeightedAverage = tx.Price;
            // BookValue is the short's CLEAN carrying value (negative), the mirror of a long's
            // BookValue = FaceValue + Premium - Discount — NOT the dirty proceeds. Leaving it 0 made the
            // read-side BvOf fall back to the dirty Consideration, so the displayed book value wrongly
            // included accrued interest (which is booked separately to Accrued Interest Payable). This
            // matches SettlementProcessor.ApplySellToHolding, which already sets a short's BookValue to
            // -(shortFace × price / 100); the booking path and the settlement path must agree.
            booking.BookValue = booking.FaceValue * booking.WeightedAverage / 100m;
            booking.Consideration = -tx.Consideration;
            return booking;
        }

        /// <summary>
        /// Extend an EXISTING short position (sell more while already short): existing -X, sell Q → -(X+Q).
        /// Unlike porfolioUpdateForShortSale (which OVERWRITES to -tx.FaceValue for a fresh short), this is
        /// additive so it doesn't wipe the existing short. Shorts carry no premium/discount/cost basis.
        /// </summary>
        public static SecurityBooking porfolioUpdateForExtendShort(this SecurityBooking booking, SecurityTransaction tx)
        {
            // Blend the weighted-average SHORT SALE price (clean, face-weighted) across the existing short
            // and this additional short — the mirror of the long moving WA — BEFORE growing the face.
            // (Per the FVPL PRD, the "no weighted average for shorts" rule was cancelled.)
            var existingShortFace = Math.Abs(booking.FaceValue);   // |current short|
            var addedFace = Math.Abs(tx.FaceValue);                // this short's face
            var totalFace = existingShortFace + addedFace;
            if (totalFace > 0m)
                booking.WeightedAverage = (existingShortFace * booking.WeightedAverage + addedFace * tx.Price) / totalFace;

            booking.FaceValue -= tx.FaceValue;              // more negative
            booking.Position -= tx.FaceValue;
            booking.Premium = 0;
            booking.Discount = 0;
            booking.Discount_Premium = 0;
            // Clean carrying value of the (now larger) short at its blended sale price — negative, and
            // excludes accrued interest. See the note in porfolioUpdateForShortSale.
            booking.BookValue = booking.FaceValue * booking.WeightedAverage / 100m;
            booking.Consideration -= tx.Consideration;      // accumulate short proceeds
            return booking;
        }
        private static void UpdatePositionforBuy(SecurityBooking booking, SecurityTransaction transaction)
        {
            if (transaction.BookingType == BookingType.CouterParty)
            {
                booking.Consideration = booking.Consideration + transaction.Consideration;
                booking.FaceValue = booking.FaceValue + transaction.FaceValue;
                booking.Position = booking.Position + transaction.FaceValue;

                // ✅ FIX: Also accumulate Premium/Discount here if set on transaction
                // (Or let CalculateWeightedAveragePrice handle it)
            }
            else
            {
                booking.Consideration = booking.Consideration - transaction.Consideration;
                booking.FaceValue = booking.FaceValue - transaction.FaceValue;
                booking.Position = booking.Position - transaction.FaceValue;
            }
        }


        public static void CalculateWeightedAveragePrice(SecurityBooking booking, SecurityTransaction tx)
        {
            var cleanValue = tx.FaceValue * (tx.Price / 100m);

            // Calculate transaction's Premium/Discount
            decimal txPremium = 0;
            decimal txDiscount = 0;
            decimal txBookValue = 0;

            if (tx.Price == 100)
            {
                // At PAR - no premium or discount
                txBookValue = tx.FaceValue;
                txPremium = 0;
                txDiscount = 0;
            }
            else if (tx.Price > 100)
            {
                // Premium purchase
                txPremium = cleanValue - tx.FaceValue;
                txDiscount = 0;
                txBookValue = cleanValue;  // ✅ FIX: Use cleanValue, not FV + (cleanValue - FV)
            }
            else if (tx.Price < 100)
            {
                // Discount purchase
                txPremium = 0;
                txDiscount = tx.FaceValue - cleanValue;
                txBookValue = cleanValue;  // ✅ FIX: Use cleanValue (was: FV + (FV - cleanValue) = WRONG!)
            }

            // Store on transaction for reference
            tx.Premium = txPremium;
            tx.Discount = txDiscount;
            tx.BookValue = txBookValue;

            // ════════════════════════════════════════════════════════════════════
            // ✅ FIX: ACCUMULATE Premium/Discount (don't overwrite!)
            // Per Dome Doc: Total Premium = existing + new
            // ════════════════════════════════════════════════════════════════════
            booking.Premium = booking.Premium + txPremium;
            booking.Discount = booking.Discount + txDiscount;
            booking.Discount_Premium = booking.Premium - booking.Discount;

            // ════════════════════════════════════════════════════════════════════
            // Recalculate BookValue per Dome Doc
            // BookValue = FaceValue + Premium - Discount
            // ════════════════════════════════════════════════════════════════════
            booking.BookValue = booking.FaceValue + booking.Premium - booking.Discount;

            // ════════════════════════════════════════════════════════════════════
            // Calculate Weighted Average per Dome Doc
            // WA = BookValue / FaceValue * 100
            // ════════════════════════════════════════════════════════════════════
            if (booking.FaceValue > 0)
            {
                booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100;
            }
            else if (booking.FaceValue == 0)
            {
                // Flat position — most commonly a short that's just been exactly covered. Premium/
                // Discount/BookValue must reset here too, not just WeightedAverage: the txPremium/
                // txDiscount computed above for a cover leg is a reversal of the short liability (its
                // clean-cost-vs-face delta), not a premium/discount on newly acquired securities, and
                // must not leak into whatever position is built next by a later call on this same
                // booking. Mirrors porfolioUpdateForSell's equivalent reset on the sell side, and the
                // Short+Buy spec's "Short WA Price = Reset" / "must not form part of the new long
                // weighted-average cost" (Weighted Average Cost Behaviour, Short -> Zero -> Long).
                booking.Premium = 0;
                booking.Discount = 0;
                booking.Discount_Premium = 0;
                booking.BookValue = 0;
                booking.WeightedAverage = 0;
            }
            else // booking.FaceValue < 0: still SHORT after a partial cover (buy-back)
            {
                // Preserve the weighted-average short SALE price — a partial cover reduces the short
                // quantity but not the average price it was established at, so we must NOT recompute/zero
                // WeightedAverage here. But BookValue set by line 227 above is wrong for a short: the cover
                // leg's txPremium/txDiscount were accumulated into booking.Premium/Discount, which a short
                // must not carry, so FaceValue + Premium - Discount is polluted. A short's book value is
                // its CLEAN carrying value = remaining short face × its (unchanged) sale price, negative —
                // consistent with porfolioUpdateForShortSale/ExtendShort and SettlementProcessor.
                booking.Premium = 0;
                booking.Discount = 0;
                booking.Discount_Premium = 0;
                booking.BookValue = booking.FaceValue * booking.WeightedAverage / 100m;
            }

            // Calculate DirtyPrice
            var totalConsideration = booking.Consideration;
            var totalFaceValue = booking.FaceValue;
            var totalAccruedInterest = booking.AccruedInterest + tx.AccruedInterest;

            if (totalFaceValue <= 0)
                return;

            var weightedDirtyPrice = (totalConsideration / totalFaceValue) * 100m;

            // SEC-274: store the weighted-average clean/dirty price and accrued interest at 12 dp so the
            // instrument-detail clean price isn't truncated (was 6 dp / 2 dp → showed as ~2 dp downstream).
            booking.DirtyPrice = Math.Round(weightedDirtyPrice, 12);
            booking.AccruedInterest = Math.Round(totalAccruedInterest, 12);
            booking.Price = Math.Round(booking.WeightedAverage, 12);  // Clean price = WA
        }
      
    }
}

//private static void UpdatePositionforBuy(SecurityBooking booking, SecurityTransaction transaction)
//{
//    if (transaction.BookingType == BookingType.CouterParty)
//    {
//        booking.Consideration =(booking.Consideration + transaction.Consideration);
//        booking.FaceValue = (booking.FaceValue + transaction.FaceValue);
//        booking.Position = (booking.Position + transaction.FaceValue);
//    }
//    else
//    {
//        booking.Consideration = (booking.Consideration - transaction.Consideration);
//        booking.FaceValue = (booking.FaceValue - transaction.FaceValue);
//        booking.Position = (booking.Position - transaction.FaceValue);
//    }
//}


//public static void CalculateWeightedAveragePrice(SecurityBooking booking, SecurityTransaction tx)
//{
//    decimal bookedValue = 0m;
//    var cleanValue = tx.FaceValue * (tx.Price / 100m);

//    if (tx.Price == 100)
//    {
//      bookedValue = tx.FaceValue;
//    }

//    else if (tx.Price > 100)
//    {
//        bookedValue = tx.FaceValue + (cleanValue - tx.FaceValue);
//        booking.Premium = cleanValue - tx.FaceValue;
//    }

//    else if (tx.Price < 100)
//    {
//        bookedValue = tx.FaceValue + (tx.FaceValue - cleanValue);
//        booking.Discount = tx.FaceValue - cleanValue;
//    }

//    var newBookValue = booking.BookValue + cleanValue;
//    var weightedAverage = (booking.BookValue + bookedValue) / (booking.FaceValue);

//    booking.BookValue = newBookValue;
//    //booking.WeightedAverage = weightedAverage;
//    booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100;
//    tx.BookValue = bookedValue;



//    var totalConsideration =
//        (booking?.Consideration ?? 0m) +
//        (tx?.Consideration ?? 0m);

//    var totalFaceValue =
//        (booking?.FaceValue ?? 0m) +
//        (tx?.FaceValue ?? 0m);

//    var totalAccruedInterest =
//        (booking?.AccruedInterest ?? 0m) +
//        (tx?.AccruedInterest ?? 0m);

//    if (totalFaceValue <= 0)
//        return;

//    // ✅ Book value (amortised cost basis)
//    var bookValue = totalConsideration - totalAccruedInterest;

//    // ✅ Weighted Average Dirty Price
//    var weightedDirtyPrice = (totalConsideration / totalFaceValue) * 100m;

//    // ✅ Weighted Average Clean Price
//    var weightedCleanPrice = (bookValue / totalFaceValue) * 100m;

//    booking.DirtyPrice = Math.Round(weightedDirtyPrice, 6);
//    booking.AccruedInterest = Math.Round(totalAccruedInterest, 2);
//    booking.Price = Math.Round(weightedCleanPrice, 6);
//}