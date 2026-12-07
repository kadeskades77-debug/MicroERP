namespace MicroERP.Application.Common.Exceptions
{
    public class StalePositionAssignmentException : Exception
    {
        public StalePositionAssignmentException()
            : base(
                "The employee's position changed concurrently.")
        {
        }
    }
}
