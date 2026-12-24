using Application.Commands.Driver;
using Application.Common.Models;
using Application.DTO.CustomerDtos;
using Application.DTO.DriverDtos;
using Application.Helpers;
using Application.Interfaces;
using Application.Mappings;
using Application.Queries.Driver;
using AutoMapper;
using Domain.Common.Models;
using Domain.Constants;
using Domain.Entities;
using Domain.Exceptions;
using MediatR;
using WebApi.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Diagnostics.Contracts;

namespace WebApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = AppPermissions.DriversLookup)]
    public class DriverController : ControllerBase
    {
        private readonly IDriverService _service;
        private readonly IMapper _mapper;
        private readonly IMediator _mediator;
        private readonly IBusinessDayService _businessDayService;

        public DriverController(IDriverService service, IMapper mapper, IMediator mediator, IBusinessDayService businessDayService)
        {
            _service = service;
            _mapper = mapper;
            _mediator = mediator;
            _businessDayService = businessDayService;
        }

        /// <summary>Order counts reveal history, so they follow the page permission and today-only limit.</summary>
        private bool CanViewOrderCounts =>
            StaffAccessHelper.HasPermission(User, StaffPermissions.Drivers) && !StaffAccessHelper.IsTodayOrdersOnly(User);

        /// <summary>"month" = open business month to date; anything else = all time.</summary>
        private async Task<(DateTime? Start, DateTime? End)> ResolvePeriodAsync(string period)
        {
            if (!string.Equals(period, "month", StringComparison.OrdinalIgnoreCase))
                return (null, null);
            var (start, end) = OrderDateRanges.CurrentMonthMtd(await _businessDayService.GetCurrentBusinessDateAsync());
            return (start, end);
        }

        /// <summary>Personal documents stay with staff who manage drivers.</summary>
        private void RedactForLookup(IEnumerable<DriverDTO> drivers)
        {
            if (StaffAccessHelper.HasPermission(User, StaffPermissions.Drivers))
                return;
            foreach (var driver in drivers)
            {
                driver.PassportNumber = string.Empty;
                driver.EmergencyPhone = string.Empty;
                driver.BloodType = string.Empty;
                driver.Address = string.Empty;
            }
        }

        [HttpGet("GetAll")]
        [Authorize(Roles = AppPermissions.DriversLookup)]
        public async Task<ApiResultModel<IEnumerable<DriverDTO>>> GetAllAsync()
        {
            try
            {
                GetAllDriversQuery getAllDriversQuery = new GetAllDriversQuery();
                var result = await _mediator.Send(getAllDriversQuery);
                var resultDTO = _mapper.Map<IEnumerable<DriverDTO>>(result);
                var list = resultDTO.ToList();
                RedactForLookup(list);
                return new ApiResultModel<IEnumerable<DriverDTO>>(list);
            }
            catch (DeliveryCoreException ex)
            {
                return new ApiResultModel<IEnumerable<DriverDTO>>(ex.Code, ex.Message, []);
            }
            catch (Exception ex)
            {
                return new ApiResultModel<IEnumerable<DriverDTO>>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, []);
            }

        }

        [HttpGet]
        [Authorize(Roles = AppPermissions.DriversLookup)]
        public async Task<ApiResultModel<DriverDTO>> GetAsync(int id)
        {
            try
            {
                GetDriverByIdQuery getDriverByIdQuery = new GetDriverByIdQuery(id);
                var result = await _mediator.Send(getDriverByIdQuery);

                var resulDtot = _mapper.Map<DriverDTO>(result);
                if (resulDtot is null)
                    return new ApiResultModel<DriverDTO>(ErrorCodes.DATABASE_RECORD_NOT_FOUND_CODE, "السجل غير موجود", null);
                if (CanViewOrderCounts)
                {
                    var ranking = await _service.GetOrderRankingAsync(null, null);
                    resulDtot.OrdersCount = ranking.CountOf(id);
                    resulDtot.OrdersRank = ranking.RankOf(id);
                }
                RedactForLookup([resulDtot]);
                return new ApiResultModel<DriverDTO>(resulDtot);
            }
            catch (DeliveryCoreException ex)
            {
                return new ApiResultModel<DriverDTO>(ex.Code, ex.Message, null);
            }
            catch (Exception ex)
            {
                return new ApiResultModel<DriverDTO>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, null);

            }

        }

        [HttpPost]
        [Authorize(Roles = AppPermissions.DriversAccess)]
        public async Task<ApiResultModel<CreateUpdateDriverDTO>> AddAsync(CreateUpdateDriverDTO createDriverDTO)
        {
            try
            {
                var driver = _mapper.Map<Driver>(createDriverDTO);
                CreateDriverCommand createDriverCommand = new (driver);

                var result = await _mediator.Send(createDriverCommand);
                var resultDriver= _mapper.Map<CreateUpdateDriverDTO>(result);

                return new ApiResultModel<CreateUpdateDriverDTO>(resultDriver);
            }
            catch (DeliveryCoreException ex)
            {
                return new ApiResultModel<CreateUpdateDriverDTO>(ex.Code, ex.Message, null);
            }
            catch (Exception ex)
            {
                return new ApiResultModel<CreateUpdateDriverDTO>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, null);
            }

        }

        [HttpDelete]
        [Authorize(Roles = AppPermissions.DriversAccess)]
        public async Task<ApiResultModel<bool>> DeleteAsync(int id)
        {
            try
            {
                DeleteDriverCommand deleteDriverCommand = new (id);
                var result = await _mediator.Send(deleteDriverCommand);
                return new ApiResultModel<bool>(true);
            }
            catch (DeliveryCoreException ex)
            {
                //  _logger.LogWarning(ex, "");
                return new ApiResultModel<bool>(ex.Code, ex.Message, false);
            }
            catch (Exception ex)
            {
                //_logger.LogWarning(ex, "")
                return new ApiResultModel<bool>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, false);
            }

        }

        [HttpPut]
        [Authorize(Roles = AppPermissions.DriversAccess)]
        public async Task<ApiResultModel<bool>> UpdateAsync(CreateUpdateDriverDTO createUpdateDriverDTO)
        {
            try
            {
                var driver = _mapper.Map<Driver>(createUpdateDriverDTO);
                UpdateDriverCommand command = new (driver);
               await  _mediator.Send(command);
                return new ApiResultModel<bool>(true);
            }
            catch (DeliveryCoreException ex)
            {
                //  _logger.LogWarning(ex, "");
                return new ApiResultModel<bool>(ex.Code, ex.Message, false);
            }
            catch (Exception ex)
            {
                //_logger.LogWarning(ex, "")
                return new ApiResultModel<bool>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, false);
            }

        }



        [HttpGet("GetDriversPaged")]
        [Authorize(Roles = AppPermissions.DriversAccess)]
        public async Task<ApiResultModel<PagedList<Driver>>> GetDriversPaged(int page = 1, int pageSize = 10)
        {
            try
            {
                GetAllPagedDriversQuery getAllPagedDriversQuery = new (page, pageSize);
                var result =await _mediator.Send(getAllPagedDriversQuery);

                return new ApiResultModel<PagedList<Driver>>(result);

            }
            catch (DeliveryCoreException ex)
            {
                //  _logger.LogWarning(ex, "");
                return new ApiResultModel<PagedList<Driver>>(ex.Code, ex.Message, null);
            }
            catch (Exception ex)
            {
                //_logger.LogWarning(ex, "")
                return new ApiResultModel<PagedList<Driver>>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, null);
            }

        }

        [HttpGet("SearchDrivers")]
        public async Task<ApiResultModel<PagedList<DriverDTO>>> SearchDriversAsync(
            string searchTerm,
            int page = 1,
            int pageSize = 10,
            bool withCounts = false,
            string sortBy = null,
            string period = null)
        {
            try
            {
                var counts = withCounts && CanViewOrderCounts;
                var (start, end) = counts ? await ResolvePeriodAsync(period) : (null, null);

                PagedList<Driver> result;
                if (counts && string.Equals(sortBy, "orders", StringComparison.OrdinalIgnoreCase))
                    result = await _service.SearchDriversByOrdersAsync(searchTerm, page, pageSize, start, end);
                else
                    result = await _mediator.Send(new GetAllSearchPagedDriversQuery(searchTerm, page, pageSize));

                var mappedResults = _mapper.MapPagedList<Driver, DriverDTO>(result);
                if (counts)
                {
                    var ranking = await _service.GetOrderRankingAsync(start, end);
                    foreach (var item in mappedResults.Entities)
                    {
                        item.OrdersCount = ranking.CountOf(item.Id);
                        item.OrdersRank = ranking.RankOf(item.Id);
                    }
                }

                RedactForLookup(mappedResults.Entities);
                return new ApiResultModel<PagedList<DriverDTO>>(mappedResults);
            }
            catch (DeliveryCoreException ex)
            {
                return new ApiResultModel<PagedList<DriverDTO>>(ex.Code, ex.Message, null);
            }
            catch (Exception ex)
            {
                return new ApiResultModel<PagedList<DriverDTO>>(ErrorCodes.SYS_UNKNOWN_ERROR_CODE, ErrorCodes.SYS_UNKNOWN_ERROR_MESSAGE, null);
            }
        }



    }
}
