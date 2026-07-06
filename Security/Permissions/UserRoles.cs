using ASP.MongoDb.API.Repository;
using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.Extensions.Caching.Distributed;

namespace ASP.MongoDb.API.Security.Permissions
{
    public class UserRoles
    {

        private readonly IUserRepository _userRepository;
        private readonly IDistributedCache _cache;


        public UserRoles (IUserRepository userRepository, IDistributedCache cache)
        {
            _cache = cache;
            _userRepository = userRepository;
        }
        public async Task<bool> HasRole(string id, string roleName)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null) return false;
            return user.role == roleName;
        }
    }
}
