using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Application.DTO.OrderDtos;
using DeliverySystem.ClientUI.Enums;

namespace Application.DTO.DriverDtos
{
    public class DriverDTO : PersonDTO
    {
        public decimal CommissionRate { get; set; }
        public Shift Shift { get; set; }
        public List<OrderDTO>? Orders { get; set; }

        /// <summary>Delivered orders in the requested period; null when not requested or not allowed.</summary>
        public int? OrdersCount { get; set; }

        /// <summary>Overall rank by delivered orders (1 = most); null when there are none.</summary>
        public int? OrdersRank { get; set; }
        public string BloodType { get; set; } = string.Empty;
        public string EmergencyPhone { get; set; } = string.Empty;
        public string PassportNumber { get; set; } = string.Empty;
    }

}
