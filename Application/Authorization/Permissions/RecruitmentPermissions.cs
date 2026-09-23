namespace MicroERP.Application.Authorization.Permissions
{
    public static class RecruitmentPermissions
    {
        // =========================================================
        // Job Vacancies
        // =========================================================

        public static class JobVacancy
        {
            public const string View = "Recruitment.JobVacancy.View";
            public const string Create = "Recruitment.JobVacancy.Create";
            public const string Update = "Recruitment.JobVacancy.Update";
            public const string Delete = "Recruitment.JobVacancy.Delete";
            public const string Publish = "Recruitment.JobVacancy.Publish";
            public const string Close = "Recruitment.JobVacancy.Close";
        }

        // =========================================================
        // Candidates
        // =========================================================

        public static class Candidate
        {
            public const string View = "Recruitment.Candidate.View";
            public const string Create = "Recruitment.Candidate.Create";
            public const string Update = "Recruitment.Candidate.Update";
            public const string Delete = "Recruitment.Candidate.Delete";
        }

        // =========================================================
        // Job Applications
        // =========================================================

        public static class JobApplication
        {
            public const string View = "Recruitment.JobApplication.View";
            public const string Apply = "Recruitment.JobApplication.Apply";
            public const string Update = "Recruitment.JobApplication.Update";
            public const string Withdraw = "Recruitment.JobApplication.Withdraw";
            public const string Reject = "Recruitment.JobApplication.Reject";
            public const string Screen = "Recruitment.JobApplication.Screen";
            public const string Hire = "Recruitment.JobApplication.Hire";
        }

        // =========================================================
        // Interviews
        // =========================================================

        public static class Interview
        {
            public const string View = "Recruitment.Interview.View";
            public const string Schedule = "Recruitment.Interview.Schedule";
            public const string Update = "Recruitment.Interview.Update";
            public const string Cancel = "Recruitment.Interview.Cancel";
            public const string Complete = "Recruitment.Interview.Complete";
        }

        // =========================================================
        // Interview Evaluations
        // =========================================================

        public static class InterviewEvaluation
        {
            public const string View = "Recruitment.InterviewEvaluation.View";
            public const string Create = "Recruitment.InterviewEvaluation.Create";
            public const string Update = "Recruitment.InterviewEvaluation.Update";
        }

        // =========================================================
        // Job Offers
        // =========================================================

        public static class JobOffer
        {
            public const string View = "Recruitment.JobOffer.View";
            public const string Create = "Recruitment.JobOffer.Create";
            public const string Update = "Recruitment.JobOffer.Update";
            public const string Delete = "Recruitment.JobOffer.Delete";
            public const string Send = "Recruitment.JobOffer.Send";
            public const string Withdraw = "Recruitment.JobOffer.Withdraw";
        }

        // =========================================================
        // Offer Approvals
        // =========================================================

        public static class OfferApproval
        {
            public const string Approve = "Recruitment.OfferApproval.Approve";
            public const string Reject = "Recruitment.OfferApproval.Reject";
        }

        // =========================================================
        // Recruitment Reports
        // =========================================================

        public static class RecruitmentReport
        {
            public const string View = "Recruitment.RecruitmentReport.View";
            public const string Export = "Recruitment.RecruitmentReport.Export";
        }
    }
}
