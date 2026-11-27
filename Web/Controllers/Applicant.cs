using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Web.Models;

namespace Web.Controllers
{
    public class ApplicantController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            var model = new ApplicantProfileViewModel();
            PopulateReferenceLists(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Index(ApplicantProfileViewModel model)
        {
            if (!ModelState.IsValid)
            {
                PopulateReferenceLists(model);
                return View(model);
            }

            TempData["SuccessMessage"] = "Application has been submitted successfully.";
            return RedirectToAction(nameof(Index));
        }

        private void PopulateReferenceLists(ApplicantProfileViewModel model)
        {
            model.BusinessUnits = new List<SelectListItem>();
            model.Departments = new List<SelectListItem>();
            model.ProvinceSites = new List<SelectListItem>();
            model.Positions = new List<SelectListItem>();
            model.PublicationTypes = new List<SelectListItem>();
            model.ManuscriptStatuses = new List<SelectListItem>();
            model.AuthorPositions = new List<SelectListItem>();
            model.OpenAccessModels = new List<SelectListItem>();
            model.IndexingClaimOptions = new List<SelectListItem>();
            model.ScreeningOutcomes = new List<SelectListItem>();
            model.Currencies = new List<SelectListItem>();
            model.CostCentres = new List<SelectListItem>();
        }
    }
}