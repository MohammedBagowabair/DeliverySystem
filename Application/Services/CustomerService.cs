using Application.Interfaces;
using Domain.Common.Models;
using Domain.Entities;
using Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Application.Services
{
    public class CustomerService : ICustomerService
    {
        public IApplicationDbContext _dbContext;
        public CustomerService(IApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<IEnumerable<Customer>> GetAll()
        {
            return await _dbContext.GetAsync<Customer>();
        }
        public async Task<Customer> GetById(int id)
        {
            return (await _dbContext.GetAsync<Customer>(x => x.Id == id))?.FirstOrDefault();
        }

        public async Task<Customer> Create(Customer customer)
        {
            var entity = (await _dbContext.GetAsync<Customer>(x => x.PhoneNumber1 == customer.PhoneNumber1))?.FirstOrDefault();
            if (entity != null)
            {
                throw new DeliveryCoreException(ErrorCodes.USER_ALREADY_EXISTS_CODE);
            }
            return await _dbContext.AddAsync<Customer>(customer);
        }
        public async Task Update(Customer customer)
        {
            // Only a changed phone is checked, so customers already saved with a shared number stay editable.
            var stored = await GetById(customer.Id)
                ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);
            if (!string.IsNullOrWhiteSpace(customer.PhoneNumber1) && stored.PhoneNumber1 != customer.PhoneNumber1)
            {
                var taken = await _dbContext._dbContext.Set<Customer>()
                    .AnyAsync(c => c.Id != customer.Id && c.PhoneNumber1 == customer.PhoneNumber1);
                if (taken)
                {
                    throw new DeliveryCoreException(
                        "رقم الهاتف مسجّل لعميل آخر.",
                        ErrorCodes.DB_UNABLE_TO_UPDATE_RECORD_CODE,
                        null);
                }
            }

            await _dbContext.UpdateAsync(customer);
        }

        public async Task UpdateAddress(int id, string address)
        {
            var customer = await _dbContext._dbContext.Set<Customer>().FirstOrDefaultAsync(c => c.Id == id)
                ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);
            customer.Address = address?.Trim() ?? string.Empty;
            await _dbContext._dbContext.SaveChangesAsync();
        }
        public async Task<bool> Delete(int id)
        {
            var hasOrders = await _dbContext._dbContext.Set<Order>().AnyAsync(o => o.CustomerId == id);
            if (hasOrders)
            {
                var customer = await _dbContext._dbContext.Set<Customer>().FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new DeliveryCoreException(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE);

                if (customer.IsActive)
                {
                    customer.IsActive = false;
                    await _dbContext._dbContext.SaveChangesAsync();
                }

                // Soft-deactivate preserves order history (CustomerName denormalized on orders).
                return true;
            }

            return await _dbContext.DeleteAsync<Customer>(id);
        }

        public async Task<int> CountAsync()
        {
            return await _dbContext.CountAsync<Customer>();
        }
        public async Task<PagedList<Customer>> GetAllPagedAsync(int page, int PageSize)
        {
            return await _dbContext.GetPagedAsync<Customer>(page, PageSize);
        }
        public Task<Application.Helpers.OrderRanking> GetOrderRankingAsync(DateTime? start, DateTime? end)
            => Application.Helpers.OrderRanking.LoadAsync(_dbContext._dbContext, o => o.CustomerId, start, end);

        public async Task<PagedList<Customer>> SearchCustomersByOrdersAsync(
            string searchTerm, int page, int pageSize, DateTime? start, DateTime? end)
        {
            page = Math.Max(page, 1);
            searchTerm = searchTerm?.Trim()?.ToLower();
            var query = _dbContext._dbContext.Set<Customer>().AsNoTracking();
            if (!string.IsNullOrEmpty(searchTerm))
                query = query.Where(p => p.FullName.ToLower().Contains(searchTerm) || p.PhoneNumber1.Contains(searchTerm));

            var orders = Application.Helpers.OrderRanking.Delivered(_dbContext._dbContext, start, end);
            var total = await query.CountAsync();
            // Sorted in the database, before paging, so page 1 really holds the top of the whole list.
            var items = await query
                .OrderByDescending(p => orders.Count(o => o.CustomerId == p.Id))
                .ThenBy(p => p.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
            return new PagedList<Customer>(total, items, page, pageSize);
        }

        public async Task<PagedList<Customer>> SearchCustomersAsync(string searchTerm, int page, int pageSize)
        {
            // Normalize search term
            searchTerm = searchTerm?.Trim()?.ToLower();
            if (string.IsNullOrEmpty(searchTerm))
            {
                return await _dbContext.GetPagedAsync<Customer>(page, pageSize);
            }

            // Use predicate for search
            return await _dbContext.GetPagedAsync<Customer>(
                page,
                pageSize,
                d => d.FullName.ToLower().Contains(searchTerm) || d.PhoneNumber1.Contains(searchTerm)
            );
        }


    }
}
