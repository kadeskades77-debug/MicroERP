using FluentValidation;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Providers;
using MicroERP.Application.Authorization.Services;
using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Services;
using MicroERP.Application.Common.Files;
using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.Interfaces;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.Services;
using MicroERP.Application.Features.Departments.Interfaces;
using MicroERP.Application.Features.Departments.Services;
using MicroERP.Application.Features.Documents.EmployeeDocuments.Interfaces;
using MicroERP.Application.Features.Documents.EmployeeDocuments.Service;
using MicroERP.Application.Features.Documents.LeaveDocuments.Interfaces;
using MicroERP.Application.Features.Documents.LeaveDocuments.Service;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Services;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Calculators;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Helpers;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceTransactions.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceTransactions.Services;
using MicroERP.Application.Features.EmployeeAttendance.Holidays.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Holidays.Services;
using MicroERP.Application.Features.EmployeeAttendance.WorkSchedules.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.WorkSchedules.Services;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using MicroERP.Application.Features.EmployeeEvaluations.Queries.MicroERP.Application.Features.EmployeeEvaluations.Excel;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Employees.Reports.Interfaces;
using MicroERP.Application.Features.Employees.Reports.Queries;
using MicroERP.Application.Features.Employees.Services;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Services;
using MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.Services;
using MicroERP.Application.Features.Leaves.LeavePolicies.Services;
using MicroERP.Application.Features.Leaves.EmployeeLeaves.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaves.Services;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Services;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;
using MicroERP.Application.Features.Payrolls.Adjustments.Interfaces;
using MicroERP.Application.Features.Payrolls.Adjustments.Services;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Services;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Services;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.Interfaces;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.Services;
using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Interfaces;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Positions.Interfaces;
using MicroERP.Application.Features.Positions.Queries;
using MicroERP.Application.Features.Positions.Services;
using MicroERP.Application.Features.Recruitment.Applications.Interfaces;
using MicroERP.Application.Features.Recruitment.Applications.Queries;
using MicroERP.Application.Features.Recruitment.Applications.Services;
using MicroERP.Application.Features.Recruitment.BackgroundJobs;
using MicroERP.Application.Features.Recruitment.BackgroundJobs.Services;
using MicroERP.Application.Features.Recruitment.Candidates.Interfaces;
using MicroERP.Application.Features.Recruitment.Candidates.Queries;
using MicroERP.Application.Features.Recruitment.Candidates.Services;
using MicroERP.Application.Features.Recruitment.Hiring.Interfaces;
using MicroERP.Application.Features.Recruitment.Hiring.Services;
using MicroERP.Application.Features.Recruitment.Interviews.Interfaces;
using MicroERP.Application.Features.Recruitment.Interviews.Queries;
using MicroERP.Application.Features.Recruitment.Interviews.Services;
using MicroERP.Application.Features.Recruitment.JobOffers.Interfaces;
using MicroERP.Application.Features.Recruitment.JobOffers.Queries;
using MicroERP.Application.Features.Recruitment.JobOffers.Services;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using MicroERP.Application.Features.Recruitment.JobVacancies.Queries;
using MicroERP.Application.Features.Recruitment.JobVacancies.Services;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Application.Features.Recruitment.PublicCareers.Queries;
using MicroERP.Application.Features.Recruitment.PublicCareers.Services;
using MicroERP.Application.Features.Recruitment.Reports.Interfaces;
using MicroERP.Application.Features.Recruitment.Reports.Queries;
using MicroERP.Application.Features.Recruitment.Reports.Services;
using MicroERP.Application.Features.WorkforceHistory.Interfaces;
using MicroERP.Application.Features.WorkforceHistory.Queries;
using MicroERP.Application.Features.WorkforceHistory.Services;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Notifications.Services;
using MicroERP.Application.Features.Ticketing.Interfaces;
using MicroERP.Application.Features.Ticketing.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace MicroERP.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {

        services.AddAutoMapper(Assembly.GetExecutingAssembly());

        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        services.AddScoped<IPermissionDefinitionService,PermissionDefinitionService>();
        services.AddScoped<IMultiPermissionDefinitionProvider, TicketDefinitionProvider>();
        services.AddScoped<IRolePermissionGroupService,RolePermissionGroupService>();


        #region Employees

        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<IEmployeeReportQueries, EmployeeReportQueries>();
        services.AddScoped<IPositionService, PositionService>();
        services.AddScoped<IPositionQueries, PositionQueries>();
        services.AddScoped<IWorkforceHistoryService, WorkforceHistoryService>();
        services.AddScoped<IWorkforceHistoryQueries, WorkforceHistoryQueries>();
        services.AddScoped<IEmployeeDocumentService,EmployeeDocumentService>();
        services.AddScoped<IEmployeeDocumentService, EmployeeDocumentService>();
        services.AddScoped<IEmployeeProfilePhotoService, EmployeeProfilePhotoService>();
        services.AddScoped<IFileValidationService,FileValidationService>();
        #endregion


        #region EmployeeEvaluations

        services.AddScoped<IEvaluationCalculationService,EvaluationCalculationService>();
        services.AddScoped<IEvaluationTemplateService,EvaluationTemplateService>();
        services.AddScoped<IEvaluationPeriodService,EvaluationPeriodService>();
        services.AddScoped<IEmployeeEvaluationService,EmployeeEvaluationService>();
        services.AddScoped<IEmployeeEvaluationExcelExportService,EmployeeEvaluationExcelExportService>();
        services.AddScoped<IEmployeeEvaluationQueries,EmployeeEvaluationQueries>();
        services.AddScoped<IEmployeeSelfEvaluationService,EmployeeSelfEvaluationService>();
        #endregion



        #region Leaves

        services.AddScoped<IEmployeeLeaveService, EmployeeLeaveService>();
        services.AddScoped<IEmployeeSpecialLeaveService,EmployeeSpecialLeaveService>();
        services.AddScoped<IEmployeeSpecialLeaveOperationSnapshotStore, EmployeeSpecialLeaveOperationSnapshotStore>();

        // Singleton on purpose: every scope must contend on the same
        // employee-level Special Leave operation gate (Q6, Agent 2).
        services.AddSingleton<IEmployeeSpecialLeaveOperationGate, EmployeeSpecialLeaveOperationGate>();
        services.AddScoped<IEmployeeLeaveBalanceService,EmployeeLeaveBalanceService>();
        services.AddScoped<ILeaveBalanceGenerator,LeaveBalanceGeneratorService>();
        services.AddScoped<ILeavePolicyService,LeavePolicyService>();
        services.AddScoped<ILeaveCarryForwardService, LeaveCarryForwardService>();
        services.AddScoped<ILeaveCarryForwardGenerator, LeaveCarryForwardGenerator>();
        services.AddScoped<ILeavePolicyRecalculationService, LeavePolicyRecalculationService>();
        services.AddScoped<ILeaveAttachmentService,LeaveAttachmentService>();
        services.AddScoped<IHolidayService, HolidayService>();
        services.AddScoped<ILeaveAttachmentService, LeaveAttachmentService>();
        services.AddScoped<ISpecialLeaveExcelExportService, SpecialLeaveExcelExportService>();
        services.AddScoped<ISpecialLeavePdfService, SpecialLeavePdfService>();
        services.AddScoped<ILeaveBalanceExcelExportService, LeaveBalanceExcelExportService>();
        services.AddScoped<ILeaveBalancePdfService, LeaveBalancePdfService>();

        // Singleton on purpose: every scope (yearly job, hiring, employee
        // create) must contend on the same in-process generation gate.
        services.AddSingleton<ILeaveBalanceGenerationLock, LeaveBalanceGenerationLock>();

        // Q7 (Agent 2): carry-forward balance-lifecycle services — daily
        // eligibility/expiry maintenance (ruling 15 job hook) and the SOLE
        // writer of EmployeeLeaveConsumptionAllocation (ruling 2).
        // Anchored on new lines — Agent 1's registrations above are untouched.
        services.AddScoped<ILeaveCarryForwardMaintenanceService, LeaveCarryForwardMaintenanceService>();
        services.AddScoped<ILeaveConsumptionAllocationService, LeaveConsumptionAllocationService>();
        #endregion

        #region Attendance

        // Singleton on purpose: every scope (seeder, processor, ingestion)
        // must contend on the same in-process operation gate.
        services.AddSingleton<IAttendanceOperationCoordinator, AttendanceOperationCoordinator>();

        services.AddScoped<IAttendanceService,AttendanceService>();
        services.AddScoped<IAttendanceDeviceService, AttendanceDeviceService>();
        services.AddScoped<IAttendanceLogService, AttendanceLogService>();
        services.AddScoped<IEmployeeAttendanceDeviceService, EmployeeAttendanceDeviceService>();
        services.AddScoped<IAttendanceLogProcessor, AttendanceLogProcessor>();
        services.AddScoped<IAttendanceAbsentService, AttendanceAbsentService>();
        services.AddScoped<IAttendanceTransactionService,AttendanceTransactionService>();
        services.AddScoped<IShiftResolver, ShiftResolver>();
        services.AddScoped<IAttendanceCalculator, AttendanceCalculator>();
        services.AddScoped<IAttendancePolicyService, AttendancePolicyService>();
        services.AddScoped<AttendancePerformanceCalculator>();
        services.AddScoped<IAttendancePerformanceService, AttendancePerformanceService>();
        services.AddScoped<IAttendanceReportQueries,AttendanceReportService>();
        services.AddScoped<IAttendanceExcelExportService,AttendanceExcelExportService>();
        services.AddScoped<IExcelExportService,ExcelExportService>();
        services.AddScoped<IMyAttendanceQueries,MyAttendanceQueries>();
        services.AddScoped<IAttendanceRecalculateService, AttendanceRecalculateService>();
        services.AddScoped<IAttendanceCorrectionService, AttendanceCorrectionService>();
        services.AddScoped<IEmployeeOvertimeService, EmployeeOvertimeService>();
        services.AddScoped<IOvertimeApprovalSelectionStore, OvertimeApprovalSelectionStore>();
        services.AddScoped<IOvertimeApprovalSelectionCleanupService, OvertimeApprovalSelectionCleanupService>();
        services.AddScoped<IOvertimeCalculationService,OvertimeCalculationService>();
        services.AddScoped<IAttendanceOvertimeService, AttendanceOvertimeService>();
        services.AddScoped<IOvertimeReportQueries, OvertimeReportQueries>();
        services.AddScoped<IOvertimePolicyService, OvertimePolicyService>();
        services.AddScoped<IOvertimeExcelExportService,OvertimeExcelExportService>();
        services.AddScoped<IEmployeeOvertimePdfService,EmployeeOvertimePdfService>();
        services.AddScoped<IAttendanceReportExcelExportService, AttendanceReportExcelExportService>();
        services.AddScoped<IWorkScheduleService,WorkScheduleService>();
#endregion

        # region Payroll

        services.AddScoped<IPayrollService, PayrollService>();
        services.AddScoped<IPayrollPolicyService, PayrollPolicyService>();
        services.AddScoped<IEmployeeSalaryComponentService,EmployeeSalaryComponentService>();
        services.AddScoped<ISalaryComponentService, SalaryComponentService>();
        services.AddScoped<IPayrollCalculator, PayrollCalculator>();
        services.AddScoped<IAttendancePayrollCalculator,AttendancePayrollCalculator>();
        services.AddScoped<IPayrollAdjustmentService,PayrollAdjustmentService>();
        services.AddScoped<IPayrollReportQueries, PayrollReportQueries>();
        services.AddScoped<IPayrollExcelExportService,PayrollExcelExportService>();
        services.AddScoped<IUnpaidLeavePayrollCalculator,UnpaidLeavePayrollCalculator>();
        services.AddScoped<OvertimePayrollCalculator>();
        services.AddScoped<IEmployeePayslipPdfService,EmployeePayslipPdfService>();
        services.AddScoped<IPayrollBulkPayslipPdfService,PayrollBulkPayslipPdfService>();
        services.AddScoped<IMyPayslipPdfService,MyPayslipPdfService>();
        services.AddScoped<IPayrollSummaryPdfService,PayrollSummaryPdfService>();
        services.AddScoped<IPayrollStatisticsPdfService,PayrollStatisticsPdfService>();
        services.AddScoped<IPayrollDetailsPdfService,PayrollDetailsPdfService>();
        services.AddScoped<IAdjustmentPdfService,AdjustmentPdfService>();
        services.AddScoped<IEmployeePayrollHistoryPdfService,EmployeePayrollHistoryPdfService>();
        services.AddScoped<IPayrollTrendPdfService,PayrollTrendPdfService>();
        services.AddScoped<IPayrollReconciliationPdfService,PayrollReconciliationPdfService>();
        services.AddScoped<IPayrollComparisonPdfService,PayrollComparisonPdfService>();
        services.AddScoped<IAttendanceDeductionPdfService,AttendanceDeductionPdfService>();
        services.AddScoped<IBankTransferPdfService,BankTransferPdfService>();
        services.AddScoped<IPayrollRecordsPdfService,PayrollRecordsPdfService>();
        services.AddScoped<IEmployeeLoanService,EmployeeLoanService>();
        services.AddScoped<IEmployeeLoanInstallmentService,EmployeeLoanInstallmentService>();
        services.AddScoped<IEmployeeBankAccountService, EmployeeBankAccountService>();

        #endregion

        #region Tickets

        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<ITicketCategoryService, TicketCategoryService>();
        services.AddScoped<ITicketCommentService, TicketCommentService>();
        services.AddScoped<ITicketAssignmentService, TicketAssignmentService>();
        services.AddScoped<ITicketAttachmentService, TicketAttachmentService>();
        services.AddScoped<ITicketHistoryService, TicketHistoryService>();
        services.AddScoped<ITicketNumberGenerator, TicketNumberGenerator>();
        services.AddScoped<ITicketVisibilityService, TicketVisibilityService>();
        #endregion

        #region Notifications

        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationRecipientResolver, NotificationRecipientResolver>();

        #endregion

        #region Recruitment

        services.AddScoped<IJobVacancyService, JobVacancyService>();
        services.AddScoped<IJobVacancyQueries, JobVacancyQueries>();
        services.AddScoped<ICandidateService, CandidateService>();
        services.AddScoped<ICandidateQueries, CandidateQueries>();
        services.AddScoped<IJobApplicationService, JobApplicationService>();
        services.AddScoped<IJobApplicationQueries, JobApplicationQueries>();
        services.AddScoped<IInterviewService, InterviewService>();
        services.AddScoped<IInterviewQueries, InterviewQueries>();
        services.AddScoped<IInterviewEvaluationService, InterviewEvaluationService>();
        services.AddScoped<IJobOfferService, JobOfferService>();
        services.AddScoped<IJobOfferQueries, JobOfferQueries>();
        services.AddScoped<IHiringService, HiringService>();
        services.AddScoped<IRecruitmentExpirationService, RecruitmentExpirationService>();
        services.AddScoped<IRecruitmentReportQueries, RecruitmentReportQueries>();
        services.AddScoped<IRecruitmentReportExcelExportService, RecruitmentReportExcelExportService>();
        services.AddScoped<IRecruitmentReportPdfService, RecruitmentReportPdfService>();
        services.AddScoped<IPublicJobVacancyQueries, PublicJobVacancyQueries>();
        services.AddScoped<IPublicJobVacancyService, PublicJobVacancyService>();
        services.AddScoped<IPublicJobApplicationQueries, PublicJobApplicationQueries>();
        services.AddScoped<IPublicJobApplicationService, PublicJobApplicationService>();
        services.AddScoped<IPublicApplicationTrackingService, PublicApplicationTrackingService>();
        services.AddScoped<IApplicationReferenceGenerator, ApplicationReferenceGenerator>();
        services.AddScoped<IApplicationTrackingChallengeCleanupService, ApplicationTrackingChallengeCleanupService>();

        #endregion

        return services;
    }
}