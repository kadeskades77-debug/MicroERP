using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Queries
{
    public class LeaveCarryForwardQueries : ILeaveCarryForwardQueries
    {
        private readonly ApplicationDbContext _context;


        public LeaveCarryForwardQueries(
            ApplicationDbContext context)
        {
            _context = context;
        }



        public async Task<List<EmployeeLeaveCarryForward>> GetAllAsync(
            int? statusId,
            int? sourceYear,
            int? employeeId,
            CancellationToken cancellationToken = default)
        {
            var query = _context.EmployeeLeaveCarryForwards
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .AsNoTracking()
                .AsQueryable();


            if (statusId.HasValue)
            {
                var status = (CarryForwardStatus)statusId.Value;

                query = query.Where(x => x.Status == status);


                // Q7 (Agent 1): pending rows whose validity window has
                // lapsed are hidden from the pending list — a read-time
                // filter only; no lazy status mutation (expiry is Agent 2's
                // maintenance job).
                if (status == CarryForwardStatus.Pending)
                {
                    var today = DateOnly.FromDateTime(
                        DateTime.UtcNow.Date);

                    query = query.Where(x => x.ValidTo >= today);
                }
            }


            if (sourceYear.HasValue)
                query = query.Where(x => x.SourceYear == sourceYear.Value);


            if (employeeId.HasValue)
                query = query.Where(x => x.EmployeeId == employeeId.Value);


            return await query
                .OrderByDescending(x => x.Id)
                .ToListAsync(cancellationToken);
        }


        public async Task<EmployeeLeaveCarryForward?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            return await _context.EmployeeLeaveCarryForwards
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);
        }


        public async Task<List<EmployeeLeaveCarryForward>> GetByIdsAsync(
            List<int> ids,
            CancellationToken cancellationToken = default)
        {
            return await _context.EmployeeLeaveCarryForwards
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .AsNoTracking()
                .Where(x => ids.Contains(x.Id))
                .ToListAsync(cancellationToken);
        }
    }
}
