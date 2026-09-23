using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;

namespace MicroERP.Application.Authorization.Providers;

public class RecruitmentDefinitionProvider
    : IMultiPermissionDefinitionProvider
{
    public IEnumerable<PermissionGroupDefinition> Groups =>
    [
        new(
            key: "JobVacancy",
            name: "Job Vacancies",
            description: "Job Vacancy Management",
            isSystem: true),

        new(
            key: "Candidate",
            name: "Candidates",
            description: "Candidate Management",
            isSystem: true),

        new(
            key: "JobApplication",
            name: "Job Applications",
            description: "Job Application Management",
            isSystem: true),

        new(
            key: "Interview",
            name: "Interviews",
            description: "Interview Management",
            isSystem: true),

        new(
            key: "InterviewEvaluation",
            name: "Interview Evaluations",
            description: "Interview Evaluation Management",
            isSystem: true),

        new(
            key: "JobOffer",
            name: "Job Offers",
            description: "Job Offer Management",
            isSystem: true),

        new(
            key: "OfferApproval",
            name: "Offer Approvals",
            description: "Offer Approval Management",
            isSystem: true),

        new(
            key: "RecruitmentReport",
            name: "Recruitment Reports",
            description: "Recruitment Report Management",
            isSystem: true)
    ];

    public IEnumerable<PermissionDefinition> GetPermissions()
    {
        // =========================================================
        // Job Vacancy
        // =========================================================

        yield return new(
            "JobVacancy",
            RecruitmentPermissions.JobVacancy.View,
            "View Job Vacancies",
            "Allows viewing job vacancies.");

        yield return new(
            "JobVacancy",
            RecruitmentPermissions.JobVacancy.Create,
            "Create Job Vacancy",
            "Allows creating job vacancies.");

        yield return new(
            "JobVacancy",
            RecruitmentPermissions.JobVacancy.Update,
            "Update Job Vacancy",
            "Allows updating job vacancies.");

        yield return new(
            "JobVacancy",
            RecruitmentPermissions.JobVacancy.Delete,
            "Delete Job Vacancy",
            "Allows deleting job vacancies.");

        yield return new(
            "JobVacancy",
            RecruitmentPermissions.JobVacancy.Publish,
            "Publish Job Vacancy",
            "Allows publishing job vacancies.");

        yield return new(
            "JobVacancy",
            RecruitmentPermissions.JobVacancy.Close,
            "Close Job Vacancy",
            "Allows closing job vacancies.");


        // =========================================================
        // Candidate
        // =========================================================

        yield return new(
            "Candidate",
            RecruitmentPermissions.Candidate.View,
            "View Candidates",
            "Allows viewing candidates.");

        yield return new(
            "Candidate",
            RecruitmentPermissions.Candidate.Create,
            "Create Candidate",
            "Allows creating candidates.");

        yield return new(
            "Candidate",
            RecruitmentPermissions.Candidate.Update,
            "Update Candidate",
            "Allows updating candidates.");

        yield return new(
            "Candidate",
            RecruitmentPermissions.Candidate.Delete,
            "Delete Candidate",
            "Allows deleting candidates.");


        // =========================================================
        // Job Application
        // =========================================================

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.View,
            "View Job Applications",
            "Allows viewing job applications.");

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.Apply,
            "Apply for Job",
            "Allows applying for job vacancies.");

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.Update,
            "Update Job Application",
            "Allows updating job applications.");

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.Withdraw,
            "Withdraw Job Application",
            "Allows withdrawing job applications.");

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.Reject,
            "Reject Job Application",
            "Allows rejecting job applications.");

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.Screen,
            "Screen Job Application",
            "Allows screening job applications.");

        yield return new(
            "JobApplication",
            RecruitmentPermissions.JobApplication.Hire,
            "Hire Candidate",
            "Allows hiring candidates from job applications.");


        // =========================================================
        // Interview
        // =========================================================

        yield return new(
            "Interview",
            RecruitmentPermissions.Interview.View,
            "View Interviews",
            "Allows viewing interviews.");

        yield return new(
            "Interview",
            RecruitmentPermissions.Interview.Schedule,
            "Schedule Interview",
            "Allows scheduling interviews.");

        yield return new(
            "Interview",
            RecruitmentPermissions.Interview.Update,
            "Update Interview",
            "Allows updating interviews.");

        yield return new(
            "Interview",
            RecruitmentPermissions.Interview.Cancel,
            "Cancel Interview",
            "Allows cancelling interviews.");

        yield return new(
            "Interview",
            RecruitmentPermissions.Interview.Complete,
            "Complete Interview",
            "Allows completing interviews.");


        // =========================================================
        // Interview Evaluation
        // =========================================================

        yield return new(
            "InterviewEvaluation",
            RecruitmentPermissions.InterviewEvaluation.View,
            "View Interview Evaluations",
            "Allows viewing interview evaluations.");

        yield return new(
            "InterviewEvaluation",
            RecruitmentPermissions.InterviewEvaluation.Create,
            "Create Interview Evaluation",
            "Allows creating interview evaluations.");

        yield return new(
            "InterviewEvaluation",
            RecruitmentPermissions.InterviewEvaluation.Update,
            "Update Interview Evaluation",
            "Allows updating interview evaluations.");


        // =========================================================
        // Job Offer
        // =========================================================

        yield return new(
            "JobOffer",
            RecruitmentPermissions.JobOffer.View,
            "View Job Offers",
            "Allows viewing job offers.");

        yield return new(
            "JobOffer",
            RecruitmentPermissions.JobOffer.Create,
            "Create Job Offer",
            "Allows creating job offers.");

        yield return new(
            "JobOffer",
            RecruitmentPermissions.JobOffer.Update,
            "Update Job Offer",
            "Allows updating job offers.");

        yield return new(
            "JobOffer",
            RecruitmentPermissions.JobOffer.Delete,
            "Delete Job Offer",
            "Allows deleting job offers.");

        yield return new(
            "JobOffer",
            RecruitmentPermissions.JobOffer.Send,
            "Send Job Offer",
            "Allows sending job offers.");

        yield return new(
            "JobOffer",
            RecruitmentPermissions.JobOffer.Withdraw,
            "Withdraw Job Offer",
            "Allows withdrawing job offers.");


        // =========================================================
        // Offer Approval
        // =========================================================

        yield return new(
            "OfferApproval",
            RecruitmentPermissions.OfferApproval.Approve,
            "Approve Job Offer",
            "Allows approving job offers.");

        yield return new(
            "OfferApproval",
            RecruitmentPermissions.OfferApproval.Reject,
            "Reject Job Offer",
            "Allows rejecting job offers.");


        // =========================================================
        // Recruitment Report
        // =========================================================

        yield return new(
            "RecruitmentReport",
            RecruitmentPermissions.RecruitmentReport.View,
            "View Recruitment Reports",
            "Allows viewing recruitment reports.");

        yield return new(
            "RecruitmentReport",
            RecruitmentPermissions.RecruitmentReport.Export,
            "Export Recruitment Reports",
            "Allows exporting recruitment reports.");
    }
}
