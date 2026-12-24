using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Application.DTO.OrderDtos;

namespace Application.DTO.CustomerDtos
{
    public class CustomerDTO : PersonDTO
    {
        public List<OrderDTO>? Orders { get; set; }  // List of orders as OrderDTOs

        /// <summary>Delivered orders in the requested period; null when not requested or not allowed.</summary>
        public int? OrdersCount { get; set; }

        /// <summary>Overall rank by delivered orders (1 = most); null when there are none.</summary>
        public int? OrdersRank { get; set; }
    }

}
