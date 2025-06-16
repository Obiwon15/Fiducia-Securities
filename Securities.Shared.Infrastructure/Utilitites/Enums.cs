using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities.Shared.infrastructure.Utilitites
{
    public class Enums
    {
        public enum ProductType
        {
            [Description("Interest Bearing")]
            InterestBearing = 0,
            [Description("Non Interest Bearing")]
            NonInterestBearing = 1
        }

        public enum RequestType
        {
            Create = 0,
            Modify = 1,
            Deactivation = 2,
            Reactivation = 3
        }

        public enum RequestStatus
        {
            Pending = 0,
            Approved = 1,
            Rejected = 2
        }
    }
}
