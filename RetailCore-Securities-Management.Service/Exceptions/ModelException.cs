using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Exceptions
{
    public class ModelException : Exception
    {
        public ValidationModel Error { get; }

        public ModelException(ValidationModel error) : base("Validation Error")
        {
            Error = error;
        }
        public ModelException(string message, ValidationModel error) : base(message)
        {
            Error = error;
        }
        public ModelException(string message, ValidationModel error, Exception innerException) : base(message, innerException)
        {
            Error = error;
        }

    }

}
