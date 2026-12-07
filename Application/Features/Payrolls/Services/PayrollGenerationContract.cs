namespace MicroERP.Application.Features.Payrolls.Services
{
    // =========================================================
    // P2 - Server derived Generate / Regenerate contract.
    //
    // The operation mode is derived once at period scope by the
    // backend: zero existing Payroll records => Generate, one or more
    // => Regenerate. The Frontend never sends, selects or determines
    // the mode; both modes run through the same endpoint and the same
    // HR.Payroll.Create permission.
    //
    // PayrollGenerationReasons holds the deterministic failure strings
    // returned by PayrollService.GeneratePayrollAsync. The controller
    // maps them to the approved HTTP statuses with the approved
    // precedence (the service only ever returns ONE failure, in
    // precedence order, so the controller maps by exact string).
    // =========================================================
    public enum PayrollGenerationMode
    {
        Generate,
        Regenerate,
    }

    public static class PayrollGenerationReasons
    {
        // ---------------------------------------------------------
        // Deterministic rejection reasons. Precedence order (most
        // severe first) as evaluated by the service:
        //   1. PeriodNotFound   -> 404
        //   2. PeriodClosed     -> 409
        //   3. InvalidDates     -> 400
        //   4. Deadline passed (mode specific, 400 default in the
        //      controller classifier)
        //   5. BlockingStatuses -> 409
        //   6. NoActiveEmployees-> 422
        //   7. Anything else (invalid / incomplete employee payroll
        //      input, e.g. bank account or calculation violations)
        //                    -> 400
        // ---------------------------------------------------------

        public const string PeriodNotFound =
            "Payroll period was not found.";

        public const string PeriodClosed =
            "Payroll period is already closed.";

        public const string InvalidDates =
            "Payroll period dates are invalid.";

        // Constant on purpose: keeps the reason identical for every
        // period so the controller can classify it by exact match.
        public const string BlockingStatuses =
            "Payroll period cannot be regenerated because some " +
            "existing payroll records are not in Calculated status.";

        public const string NoActiveEmployees =
            "No active employees were found.";

        // Mode specific execution deadlines (approved rules). Both
        // are constant strings so the controller classifies them by
        // exact match; the classifier's default (400) applies since
        // these are controlled period-timing failures.
        public const string GenerateDeadlinePassed =
            "Payroll generation deadline has passed for this " +
            "payroll period.";

        public const string RegenerateDeadlinePassed =
            "Payroll regeneration deadline has passed for this " +
            "payroll period.";

        // ---------------------------------------------------------
        // Audit action names.
        // ---------------------------------------------------------

        public const string GenerateSuccessAction =
            "Generate Payroll";

        public const string RegenerateSuccessAction =
            "Regenerate Payroll";

        // Rejected attempts never reuse the success action name, so a
        // failed attempt can never be mistaken for a mutation that did
        // happen.
        public const string GenerateRejectedAction =
            "Generate Payroll Rejected";

        public const string RegenerateRejectedAction =
            "Regenerate Payroll Rejected";

        // Unexpected technical failures never reuse the rejected or
        // success action names: Outcome = "Failed" is written only
        // from the outer catch around the full Generate/Regenerate
        // flow, so a technical fault cannot be mistaken for a
        // controlled business rejection.
        public const string GenerateFailedAction =
            "Generate Payroll Failed";

        public const string RegenerateFailedAction =
            "Regenerate Payroll Failed";

        // Per-employee invalid-input reason (deterministic, exposes no
        // internal exception or technical detail).
        public static string InvalidPayrollInputFor(int employeeId) =>
            $"Payroll input is invalid or incomplete for employee " +
            $"'{employeeId}'.";

        public static string SuccessAction(PayrollGenerationMode mode) =>
            mode == PayrollGenerationMode.Generate
                ? GenerateSuccessAction
                : RegenerateSuccessAction;

        public static string RejectedAction(PayrollGenerationMode mode) =>
            mode == PayrollGenerationMode.Generate
                ? GenerateRejectedAction
                : RegenerateRejectedAction;

        public static string FailedAction(PayrollGenerationMode mode) =>
            mode == PayrollGenerationMode.Generate
                ? GenerateFailedAction
                : RegenerateFailedAction;

        public static string ModeName(PayrollGenerationMode mode) =>
            mode == PayrollGenerationMode.Generate
                ? "Generate"
                : "Regenerate";
    }

    // =========================================================
    // Approved Generate / Regenerate execution deadlines.
    //
    //   Generate    - allowed through the END of the 5th calendar
    //                 day of the month FOLLOWING the payroll period;
    //   Regenerate  - allowed through the END of the LAST calendar
    //                 day of the month following the payroll period.
    //
    // Both endpoints are INCLUSIVE until 23:59:59.9999999 in Yemen
    // local time (IANA id "Asia/Aden", UTC+03:00, no DST), so an
    // attempt is rejected only strictly AFTER the endpoint tick.
    // Example, period January 2027: Generate passes through
    // 2027-02-05 23:59:59.9999999 Aden, Regenerate through
    // 2027-02-28 23:59:59.9999999 Aden; both fail from
    // 2027-03-01 00:00:00 Aden onward.
    //
    // Month arithmetic uses DateOnly.AddMonths and
    // DateTime.DaysInMonth (never string formatting), which handles
    // month-end and leap years: the month following period (Y, M)
    // is derived by AddMonths(1), and the Regenerate endpoint is
    // the DaysInMonth of that following month.
    //
    // The deadline is selected from the SERVER DERIVED operation
    // mode only; the client cannot supply or influence it. A period
    // whose Generate deadline passed still has zero records, so it
    // remains mode Generate and is rejected - never reinterpreted
    // as Regenerate.
    // =========================================================
    public static class PayrollGenerationDeadlines
    {
        // Requested explicitly - never UTC, never the server's local
        // zone. The fixed UTC+03:00 fallback exists only for hosts
        // whose TZ database cannot resolve IANA ids: Yemen observes
        // no DST, so UTC+03:00 is the exact Asia/Aden wall clock on
        // every contemporary date, and failing every Generate on such
        // a host would be worse than using the equivalent offset.
        private static readonly TimeZoneInfo DeadlineTimeZone =
            CreateDeadlineTimeZone();

        private static TimeZoneInfo CreateDeadlineTimeZone()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(
                    "Asia/Aden");
            }
            catch (TimeZoneNotFoundException)
            {
                return CreateFixedYemenTimeZone();
            }
            catch (InvalidTimeZoneException)
            {
                return CreateFixedYemenTimeZone();
            }
        }

        private static TimeZoneInfo CreateFixedYemenTimeZone() =>
            TimeZoneInfo.CreateCustomTimeZone(
                "Asia/Aden",
                TimeSpan.FromHours(3),
                "Yemen Standard Time",
                "Yemen Standard Time");

        // End-of-day endpoint (23:59:59.9999999) on the deadline
        // calendar day, expressed as Yemen wall-clock time
        // (Kind = Unspecified on purpose - it is compared against
        // another Aden wall-clock reading, never against a zoned
        // instant).
        public static DateTime GetDeadline(
            int periodYear,
            int periodMonth,
            PayrollGenerationMode mode)
        {
            var followingMonth =
                new DateOnly(periodYear, periodMonth, 1)
                    .AddMonths(1);

            var deadlineDay =
                mode == PayrollGenerationMode.Generate
                    ? new DateOnly(
                        followingMonth.Year,
                        followingMonth.Month,
                        5)
                    : new DateOnly(
                        followingMonth.Year,
                        followingMonth.Month,
                        DateTime.DaysInMonth(
                            followingMonth.Year,
                            followingMonth.Month));

            // TimeOnly.MaxValue == 23:59:59.9999999 exactly.
            return deadlineDay.ToDateTime(TimeOnly.MaxValue);
        }

        // True when the Yemen wall-clock instant of utcNow is
        // strictly AFTER the mode's deadline endpoint (the endpoint
        // tick itself still passes). utcNow must be Kind = Utc or
        // Unspecified (TimeZoneInfo.ConvertTimeFromUtc rejects Kind
        // = Local); callers pass DateTime.UtcNow.
        public static bool IsPassed(
            int periodYear,
            int periodMonth,
            PayrollGenerationMode mode,
            DateTime utcNow)
        {
            var nowInYemen =
                TimeZoneInfo.ConvertTimeFromUtc(
                    utcNow,
                    DeadlineTimeZone);

            return nowInYemen >
                GetDeadline(periodYear, periodMonth, mode);
        }

        public static string DeadlineReason(
            PayrollGenerationMode mode) =>
            mode == PayrollGenerationMode.Generate
                ? PayrollGenerationReasons.GenerateDeadlinePassed
                : PayrollGenerationReasons.RegenerateDeadlinePassed;
    }
}
