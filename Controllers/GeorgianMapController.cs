using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Security.Permissions;
using ASP.MongoDb.API.Services;
using Microsoft.AspNetCore.Mvc;

using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.Controllers
{
    //[Authorize(Policy = "SuperAdminPolicy")]
    [Route("api/[controller]")]
    [ApiController]
    public class GeorgianMapController : ControllerBase
    {
        private readonly IGeorgianMapRepository _georgianMapRepository;

        public GeorgianMapController(IGeorgianMapRepository georgianMapRepository) 
        {
            _georgianMapRepository = georgianMapRepository;
        }


        [HttpGet("getMapProps")]
        public async Task<IActionResult> GetAllData()
        {
            var allData = await _georgianMapRepository.GetAllAsync();

            var first = allData.FirstOrDefault();

            return Ok(first);
        }


    }
}
