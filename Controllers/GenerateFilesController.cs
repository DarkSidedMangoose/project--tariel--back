using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Mvc;

using MongoDB.Bson;
using System.Drawing;
using System.Text.RegularExpressions;
using Color = System.Drawing.Color;

namespace ASP.MongoDb.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class GenerateFilesController : ControllerBase
    {
        private readonly IGenerateFilesRepository _generateFilesRepository;
        private readonly FileLogger _logger;

        public GenerateFilesController(IGenerateFilesRepository generateFilesRepository, IConfiguration configuration)
        {
            _generateFilesRepository = generateFilesRepository;
            _logger = new FileLogger(configuration, "GenerateAPI");

        }

        [HttpGet("getAll")]
        public async Task<IActionResult> GetAll()
        {
            await _logger.WriteLogAsync("INFO", " ყველა დოკუმენტის წამოღება დაიწყო", "getAll");

            try
            {
                var result = await _generateFilesRepository.GetAllAsync();
                if (result == null || !result.Any())
                {
                    await _logger.WriteLogAsync("ERROR", " მონაცემები ვერ მოიძებნა", "getAll");
                    return NotFound("შაბლონების მონაცემების ვერ მოიძებნა");
                }

                await _logger.WriteLogAsync("SUCCESS", $" დაბრუნდა {result.Count()} ჩანაწერი", "getAll");
                return Ok(result);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"Exception: {ex.Message}", "getAll");
                return StatusCode(500, "სერვერის პრობლემა Exception-Error");
            }
        }


        [HttpGet("getTemplatesName")]
        public async Task<IActionResult> GetTemplates()
        {
            await _logger.WriteLogAsync("INFO", "შაბლონების სახელების და აიდების წამოღება დაიწყო", "getTemplates");

            var allData = await _generateFilesRepository.GetAllAsync();
            if (allData == null)
            {
                await _logger.WriteLogAsync("ERROR", " მონაცემთა ბაზასთან დაკავშირება ვერ მოხდა", "getTemplates");
                return BadRequest("მონაცემთა ბაზაზთან დაკავშირების პრობლემა");
            }

            var templateList = allData.Select(t => t.templateName).ToList();
            var templateIds = allData.Select(t => t.id).ToList();

            await _logger.WriteLogAsync("SUCCESS", $" დაბრუნდა {templateList.Count} შაბლონი", "getTemplates");

            return Ok(new
            {
                message = "შაბლონები განახლდა წარმატებით",
                templateList,
                templateIds
            });
        }


        [HttpGet("getFilteredTemplateNames")]
        public async Task<IActionResult> GetFilteredTemplateNames([FromQuery] string search)
        {
            await _logger.WriteLogAsync("INFO", "ფილტრირებული შაბლონის სახელების და Id-ების ჩატვირთვა დაიწყო ", "getFilteredTemplateNames");

            var allData = await _generateFilesRepository.GetAllAsync();
            if (allData == null)
            {
                await _logger.WriteLogAsync("ERROR", " ბაზასთან დაკავშირების პრობლემა", "getFilteredTemplateNames");
                return BadRequest("ბაზასთან კავშირის პრობლემა");
            }

            // Apply filtering if search is provided
            if (!string.IsNullOrEmpty(search))
            {
                allData = allData
                    .Where(t => t.templateName.Contains(search, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                await _logger.WriteLogAsync("SUCCESS", $" search='{search}', დაბრუნდა {allData.Count()} ჩანაწერი", "getFilteredTemplateNames");
            }
            else
            {
                await _logger.WriteLogAsync("SUCCESS", $" search=null, დაბრუნდა {allData.Count()} ჩანაწერი", "getFilteredTemplateNames");
            }

            var templateList = allData.Select(t => t.templateName).ToList();
            var templateIds = allData.Select(t => t.id).ToList();

            return Ok(new
            {
                message = "შაბლონები გაიფილტრა წარმატებით",
                templateList,
                templateIds
            });
        }


        [HttpGet("getTemplateState")]
        public async Task<IActionResult> GetTemplateState([FromQuery] string templateId)
        {
            await _logger.WriteLogAsync("INFO", "შაბლონების ინფორმაციის წამოღება დაიწყო აიდით", "getTemplateState");

            if (string.IsNullOrEmpty(templateId))
            {

                await _logger.WriteLogAsync("ERROR", " TemplateId არის null", "getTemplateState");
                return BadRequest("შაბლონის id ვერ მოიძებნა");
            }

            var templateData = await _generateFilesRepository.GetByIdAsync(templateId);
            if(templateData != null)
            {
            await _logger.WriteLogAsync("SUCCESS", $" შაბლონი {templateData.templateName} ჩამოიტვირთა წარმატებით ", "addNewTemplate");

            return Ok(templateData);

            }
            await _logger.WriteLogAsync("ERROR", " TemplateData არის null", "getTemplateState");

            return BadRequest("templateData არის null");
        }

        [HttpPost("addNewTemplate")]
        public async Task<IActionResult> AddNewTemplate([FromBody] GenerateFiles response)
        {
            await _logger.WriteLogAsync("INFO", "შაბლონების ინფორმაციის წამოღება დაიწყო ID-ით", "getTemplateState");

            if (response == null)
            {
                await _logger.WriteLogAsync("ERROR", " response არის null", "addNewTemplate");
                return BadRequest("მომხმარებლისგან მიღებული მოთხოვნა არის null");
            }

            await _generateFilesRepository.CreateAsync(response);
            await _logger.WriteLogAsync("SUCCESS", $" ახალი შაბლონი დაემატა {response.templateName}", "addNewTemplate");

            return Ok("შაბლონი დაემატა წარმატებით");
        }


        [HttpDelete("deleteTemplate")]
        public async Task<IActionResult> DeleteTemplate([FromQuery] string id)
        {
            await _logger.WriteLogAsync("INFO", " შაბლონის წაშლა დაიწყო", "deleteTemplate");

            if (!ObjectId.TryParse(id, out ObjectId objectId))
            {
                await _logger.WriteLogAsync("ERROR", " id ფორმატი არასწორია", "deleteTemplate");
                return BadRequest("Id- არასწორი ფორმატი");
            }

            var success = await _generateFilesRepository.DeleteAsync(id);
            if (!success)
            {
                await _logger.WriteLogAsync("ERROR", $" ვერ წაიშალა template Id: {id}", "deleteTemplate");
                return BadRequest($"შაბლონი ID-{id}- ს წაშლა ვერ მოხერხდა");
            }

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით წაიშალა Id: {id}", "deleteTemplate");
            return Ok($"შაბლონი {id} წაიშალა წარმატებით ბაზიდან ");
        }
        [HttpPut("updateTemplate")]
        public async Task<IActionResult> UpdateTemplate([FromBody] GenerateFiles response)
        {
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", "updateTemplate");

            if (response == null)
            {
                await _logger.WriteLogAsync("ERROR", " response არის null", "updateTemplate");
                return BadRequest("მომხმარებლისგან ვერ მოხდა ინფორმაციის მიღება");
            }

            try
            {
                await _generateFilesRepository.UpdateAsync(response.id, response);
                await _logger.WriteLogAsync("SUCCESS", $" Template {response.id} განახლდა MongoDB-ში", "updateTemplate");

                return Ok("შაბლონი დაემატა წარმატებით ბაზაზე");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"UpdateTemplate Exception: {ex.Message}", "updateTemplate");
                return StatusCode(StatusCodes.Status500InternalServerError, $"Unexpected error: {ex.Message}");
            }
        }



        private Color ParseColor(string? colorString)
        {
            if (string.IsNullOrWhiteSpace(colorString))
                return Color.Black;

            colorString = colorString.Trim().Trim('"');

            if (colorString.StartsWith("rgb"))
            {
                var match = Regex.Match(colorString, @"rgb\((\d+),\s*(\d+),\s*(\d+)\)");
                if (match.Success)
                {
                    int r = int.Parse(match.Groups[1].Value);
                    int g = int.Parse(match.Groups[2].Value);
                    int b = int.Parse(match.Groups[3].Value);
                    return Color.FromArgb(r, g, b);
                }
            }

            try
            {
                return ColorTranslator.FromHtml(colorString);
            }
            catch
            {
                return Color.Black; // fallback
            }
        }

        [HttpPost("generateWordFile")]
        public IActionResult GenerateWordFile([FromBody] GenerateFiles response)
        {
            try
            {
                _logger.WriteLogAsync("INFO", "ფაილის გენერაცია დაიწყო", "generateWordFile");

                // Sanitize templateName → მხოლოდ ალფანუმერიკული, _, -
                var safeName = Regex.Replace(response.templateName ?? "output", @"[^a-zA-Z0-9_\-]", "");
                if (string.IsNullOrWhiteSpace(safeName))
                    safeName = "output";

                var fileName = safeName + ".docx";

                using (var memStream = new MemoryStream())
                {
                    using (var wordDoc = WordprocessingDocument.Create(memStream, WordprocessingDocumentType.Document, true))
                    {
                        var mainPart = wordDoc.AddMainDocumentPart();
                        mainPart.Document = new Document(new Body());

                        if (response.templateState != null)
                        {
                            foreach (var templateStateObj in response.templateState)
                            {
                                if (templateStateObj.children != null)
                                {
                                    foreach (var child in templateStateObj.children)
                                    {
                                        if (child.textArea != null && child.textArea.Any() && child.textArea[0].type == "questionary")
                                        {
                                            foreach (var questionaryChild in child.textArea)
                                            {
                                                if (questionaryChild.questionInnerValueChildren?.context != null)
                                                {
                                                    foreach (var contextInner in questionaryChild.questionInnerValueChildren.context)
                                                    {
                                                        if (contextInner.questionAnswer == questionaryChild.questionInnerValueChildren.choosedAnswer)
                                                        {
                                                            foreach (var choosedContextInner in contextInner.answeredQuestionInner)
                                                            {
                                                                var paragraph = BuildParagraph(choosedContextInner);
                                                                mainPart.Document.Body.Append(paragraph);
                                                            }
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                        else
                                        {
                                            var paragraph = BuildParagraph(child);
                                            mainPart.Document.Body.Append(paragraph);
                                        }
                                    }
                                }
                            }
                        }

                        mainPart.Document.Save();
                    }

                    // Reset stream position
                    memStream.Position = 0;


                    _logger.WriteLogAsync("INFO", $" Word ფაილი წარმატებით შეიქმნა {fileName}", "generateWordFile");
                    // Return file directly for download
                    return File(memStream.ToArray(),
                                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                                fileName);
                }

            }
            catch (Exception ex)
            {
                _logger.WriteLogAsync("ERROR", $"GenerateWordFile Exception: {ex.Message}", "generateWordFile");
                return StatusCode(StatusCodes.Status500InternalServerError, $"პრობლემა დაუკავშირდით დეველოპერს");
            }
        }

        private Paragraph BuildParagraph(templateStructureChildren child)
        {
            var paragraph = new Paragraph();

            //if (textArea.type == "questionary")
            //{
            //    foreach (var questionInnerContext in textArea.questionInnerValueChildren.context)
            //    {
            //        if (textArea.questionInnerValueChildren.choosedAnswer == questionInnerContext.questionAnswer)
            //        {
            //            foreach (var choosedQuestionInner in questionInnerContext.answeredQuestionInner)
            //            {
            //                BuildParagraph(choosedQuestionInner);
            //            }
            //        }
            //    }


            //}


            var justification = new Justification
            {
                Val = child.justify?.ToLower() switch
                {
                    "center" => JustificationValues.Center,
                    "right" => JustificationValues.Right,
                    _ => JustificationValues.Left
                }
            };

            var pProps = new ParagraphProperties(justification);
            paragraph.AppendChild(pProps);

            if (child.textArea != null)
            {
                foreach (var textArea in child.textArea)
                {
                    var run = BuildRun(textArea);
                    paragraph.Append(run);
                }
            }

            return paragraph;
        }

        private Run BuildRun(templateStructureChildrenTextArea textArea)
        {
            var runProps = new RunProperties();
            
           
            if (textArea.className != null)
            {
                if (!string.IsNullOrEmpty(textArea.className.fontFamily))
                    runProps.RunFonts = new RunFonts { Ascii = textArea.className.fontFamily };

                runProps.FontSize = new FontSize { Val = ((textArea.className.fontSize ?? 16) * 2).ToString() };

                if (!string.IsNullOrEmpty(textArea.className.fontColor))
                    runProps.Color = new DocumentFormat.OpenXml.Wordprocessing.Color
                    {
                        Val = ConvertColorToHex(textArea.className.fontColor)
                    };

                if (textArea.className.fontStyle?.bold == true) runProps.Bold = new Bold();
                if (textArea.className.fontStyle?.italic == true) runProps.Italic = new Italic();
                if (textArea.className.fontStyle?.underline == true) runProps.Underline = new Underline { Val = UnderlineValues.Single };
            }

            var run = new Run(runProps, new Text
            {
                Text = textArea.value ?? string.Empty,
                Space = SpaceProcessingModeValues.Preserve
            });

            return run;
        }

        private string ConvertColorToHex(string colorString)
        {
            try
            {
                var color = ParseColor(colorString);
                return $"{color.R:X2}{color.G:X2}{color.B:X2}";
            }
            catch
            {
                return "000000"; // fallback to black
            }
        }

        
    }
}
