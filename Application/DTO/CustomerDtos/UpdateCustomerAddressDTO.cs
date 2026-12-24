using System.ComponentModel.DataAnnotations;

namespace Application.DTO.CustomerDtos
{
    public class UpdateCustomerAddressDTO
    {
        [StringLength(200, ErrorMessage = "العنوان طويل جداً")]
        public string? Address { get; set; }
    }
}
