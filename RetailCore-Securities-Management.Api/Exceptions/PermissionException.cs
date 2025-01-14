using System.Globalization;

namespace RetailCore_Securities_Management.Api.Exceptions
{
    public class PermissionException : Exception
    {
        public PermissionException() : base() { }

        public PermissionException(string message) : base(message) { }

        public PermissionException(string message, params object[] args)
            : base(string.Format(CultureInfo.CurrentCulture, message, args))
        {
        }
    }
}
