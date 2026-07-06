using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using System.Globalization;

namespace ASP.MongoDb.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ServerLogsController : ControllerBase
    {
        private readonly IServerLogsRepository _serverLogsRepository;

        public ServerLogsController(IServerLogsRepository serverLogsRepository)
        {
            _serverLogsRepository = serverLogsRepository;
        }

        [HttpGet("GetLogs")]
        public  async Task<IActionResult> GetDataLogs()
        {
            return Ok("yes of course");
        }
    }
}
