using System.Net;
using Microsoft.AspNetCore.Mvc;
using SearchAPI.Data;
using Shared;
using Shared.Model;

namespace SearchAPI.Controllers
{
    [ApiController]
    [Route("api")]
    public class SearchController : ControllerBase
    {
        private readonly ISearchLogic _searchLogic;
        private readonly InstanceInfo _instance;
        private readonly SearchMetrics _metrics;
        private readonly ILogger<SearchController> _logger;

        public SearchController(ISearchLogic searchLogic, InstanceInfo instance, SearchMetrics metrics, ILogger<SearchController> logger)
        {
            _searchLogic = searchLogic;
            _instance = instance;
            _metrics = metrics;
            _logger = logger;
        }

        /// <summary>
        /// GET /api/search?query=ord1 ord2&amp;maxAmount=10
        /// </summary>
        [HttpGet("search")]
        public async Task<ActionResult<SearchResult>> Search([FromQuery] string query, [FromQuery] int maxAmount = 10)
        {
            var terms = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length == 0)
                return BadRequest("Parameteren 'query' skal indeholde mindst ét ord");
            if (maxAmount < 1)
                return BadRequest("maxAmount skal være mindst 1");

            try
            {
                var result = await _searchLogic.SearchAsync(terms, maxAmount);
                result.ServedBy = _instance.Id;

                _metrics.Searched(result.TimeUsed, result.Hits);
                _logger.LogInformation("Search [{Query}] -> {Hits} hits in {Ms:F1} ms (instance {Instance})",
                    string.Join(' ', terms), result.Hits, result.TimeUsed.TotalMilliseconds, _instance.Id);

                Response.Headers["X-Instance-Id"] = _instance.Id;
                return result;
            }
            catch (Exception e)
            {
                _metrics.Failed();
                _logger.LogError(e, "Search [{Query}] failed", string.Join(' ', terms));
                return Problem("Søgningen fejlede", statusCode: (int)HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>
        /// GET /api/info - version og instans. Bruges til at se at
        /// loadbalanceren fordeler kaldene og som health check.
        /// </summary>
        [HttpGet("info")]
        public IActionResult Info([FromServices] IConfiguration config)
        {
            var databases = config.GetSection("Databases").Get<List<DatabaseOptions>>() ?? new();
            return Ok(new
            {
                instance = _instance.Id,
                version = _instance.Version,
                started = _instance.Started,
                ip = Dns.GetHostAddresses(Dns.GetHostName())
                         .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                         .Select(a => a.ToString()),
                shards = databases.Select(d => d.Name)
            });
        }
    }
}
