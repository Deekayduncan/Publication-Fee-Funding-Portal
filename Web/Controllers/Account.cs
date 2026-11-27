using Microsoft.AspNetCore.Mvc;

namespace Web.Controllers
{
    public class Account : Controller
    {
        public IActionResult Index()
        {
            return View("Verify");
        }

        public IActionResult Verify()
        {
            return View();
        }
    }
}
