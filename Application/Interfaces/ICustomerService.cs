using Domain.Common.Models;
using Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    public interface ICustomerService
    {
        Task<Customer> Create(Customer customer);
        Task Update(Customer customer);
        Task UpdateAddress(int id, string address);
        Task<bool> Delete(int id);
        Task<Customer> GetById(int id);
        Task<IEnumerable<Customer>> GetAll();

        Task<int> CountAsync();

        Task<PagedList<Customer>> GetAllPagedAsync(int page, int PageSize);

        Task<PagedList<Customer>> SearchCustomersAsync(string searchTerm, int page, int pageSize);

        /// <summary>Same search, ordered by most delivered orders in the period.</summary>
        Task<PagedList<Customer>> SearchCustomersByOrdersAsync(string searchTerm, int page, int pageSize, DateTime? start, DateTime? end);
        Task<Application.Helpers.OrderRanking> GetOrderRankingAsync(DateTime? start, DateTime? end);
    }
}
