using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
            await _logger.WriteLogAsync("INFO", "ყველა დოკუმენტის წამოღება დაიწყო", "getAll");
            try
            {
                var result = await _generateFilesRepository.GetAllAsync();
                if (result == null || !result.Any())
                {
                    await _logger.WriteLogAsync("ERROR", "მონაცემები ვერ მოიძებნა", "getAll");
                    return NotFound("შაბლონების მონაცემები ვერ მოიძებნა");
                }

                await _logger.WriteLogAsync("SUCCESS", $"დაბრუნდა {result.Count()} ჩანაწერი", "getAll");
                return Ok(result);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"Exception: {ex.Message}", "getAll");
                return StatusCode(500, "სერვერის პრობლემა");
            }
        }

        [HttpGet("getTemplatesName")]
        public async Task<IActionResult> GetTemplates([FromQuery] FirstDownloadProps response)
        {
            await _logger.WriteLogAsync("INFO", "შაბლონების და აიდების წამოღება დაიწყო", "getTemplates");

            try
            {
                var allData = await _generateFilesRepository.GetAllAsync();

                if (allData == null || !allData.Any())
                {
                    await _logger.WriteLogAsync("ERROR", "მონაცემთა ბაზასთან დაკავშირება ვერ მოხდა", "getTemplates");
                    return BadRequest("ან მონაცემთა ბაზაში არ არის არანაირი შაბლონი ან მონაცემთა ბაზასთან დაკავშირების პრობლემაა");
                }

                IEnumerable<GenerateFiles> filtered;

                if (response.baseName == "ყველა შაბლონი")
                {
                    filtered = allData.OrderByDescending(t => t.whenAdded);
                }
                else
                {
                    filtered = allData
                        .Where(t => t.isFavorite == true)
                        .OrderByDescending(t => t.whenIsFavorited);
                }

                // ↓↓↓ აქ არის პაგინაცია
                var templateList = filtered
                    .Skip(response.downloadedTemplateNumber)
                    .Take(response.definedTemplateOnDownloadClick)
                    .Select(t => new
                    {
                        templateName = t.templateName,
                        templateId = t.id,
                        category = t.category,
                        description = t.description,
                        isFavorite = t.isFavorite
                    })
                    .ToList();

                await _logger.WriteLogAsync("SUCCESS", $"დაბრუნდა {templateList.Count} შაბლონი", "getTemplates");

                return Ok(new
                {
                    message = "შაბლონები განახლდა წარმატებით",
                    templateList,
                    totalCount = filtered.Count()          // სურვილისამებრ — საერთო რაოდენობა
                });
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"Exception: {ex.Message}", "getTemplates");
                return StatusCode(500, "სერვერის პრობლემა");
            }
        }

        [HttpGet("getFilteredTemplateNames")]
        public async Task<IActionResult> GetFilteredTemplateNames([FromQuery] SearchTemplatesProps searchProps)
        {
            await _logger.WriteLogAsync("INFO", "ფილტრირებული შაბლონების წამოღება დაიწყო", "getFilteredTemplateNames");

            try
            {
                var allData = await _generateFilesRepository.GetAllAsync();

                if (allData == null)
                {
                    await _logger.WriteLogAsync("ERROR", "ბაზასთან დაკავშირების პრობლემა", "getFilteredTemplateNames");
                    return BadRequest("ბაზასთან კავშირის პრობლემა");
                }

                if (!string.IsNullOrEmpty(searchProps.search))
                {
                    allData = allData
                        .Where(t => t.templateName.Contains(searchProps.search, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }
                IEnumerable<GenerateFiles> filtered;

                if (searchProps.baseName == "ყველა შაბლონი")
                {
                    filtered = allData.OrderByDescending(t => t.whenAdded);
                }
                else
                {
                    filtered = allData
                        .Where(t => t.isFavorite == true)
                        .OrderByDescending(t => t.whenIsFavorited);
                }


                // ↓↓↓ აქ არის პაგინაცია
                var templateList = filtered
                    .Skip(searchProps.downloadedTemplateNumber)
                    .Take(searchProps.definedTemplateOnDownloadClick)
                    .Select(t => new
                    {
                        templateName = t.templateName,
                        templateId = t.id,
                        category = t.category,
                        description = t.description,
                        isFavorite = t.isFavorite
                    })
                    .ToList();

                await _logger.WriteLogAsync("SUCCESS", $"დაბრუნდა {templateList.Count} ჩანაწერი", "getFilteredTemplateNames");

                return Ok(new
                {
                    message = "შაბლონები გაიფილტრა წარმატებით",
                    templateList
                });
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"Exception: {ex.Message}", "getFilteredTemplateNames");
                return StatusCode(500, "სერვერის პრობლემა");
            }
        }

        [HttpGet("getTemplateState")]
        public async Task<IActionResult> GetTemplateState([FromQuery] string? templateId)
        {
            await _logger.WriteLogAsync("INFO", "შაბლონის ინფორმაციის წამოღება დაიწყო", "getTemplateState");

            if (string.IsNullOrEmpty(templateId))
                return BadRequest("შაბლონის id ვერ მოიძებნა");

            var templateData = await _generateFilesRepository.GetByIdAsync(templateId);
            if (templateData == null)
                return BadRequest("შაბლონი ვერ მოიძებნა");

            await _logger.WriteLogAsync("SUCCESS", $"შაბლონი {templateData.templateName} ჩამოიტვირთა", "getTemplateState");
            return Ok(templateData);
        }

        [HttpPost("addNewTemplate")]
        public async Task<IActionResult> AddNewTemplate([FromBody] GenerateFiles? response)
        {
            await _logger.WriteLogAsync("INFO", "ახალი შაბლონის დამატება დაიწყო", "addNewTemplate");

            if (response == null)
                return BadRequest("მომხმარებლისგან მიღებული მოთხოვნა არის null");

            response.whenAdded = DateTime.UtcNow;

            await _generateFilesRepository.CreateAsync(response);
            await _logger.WriteLogAsync("SUCCESS", $"ახალი შაბლონი დაემატა: {response.templateName}", "addNewTemplate");

            return Ok("შაბლონი დაემატა წარმატებით");
        }

        [HttpPut("updateTemplate")]
        public async Task<IActionResult> UpdateTemplate([FromBody] GenerateFiles response)
        {
            await _logger.WriteLogAsync("INFO", "შაბლონის განახლება დაიწყო", "updateTemplate");

            if (response == null)
                return BadRequest("მომხმარებლისგან ვერ მოხდა ინფორმაციის მიღება");

            try
            {

                await _generateFilesRepository.UpdateAsync(response.id, response);
                await _logger.WriteLogAsync("SUCCESS", $"შაბლონი {response.id} განახლდა", "updateTemplate");
                return Ok("შაბლონი განახლდა წარმატებით");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"UpdateTemplate Exception: {ex.Message}", "updateTemplate");
                return StatusCode(500, $"Unexpected error: {ex.Message}");
            }
        }

        [HttpDelete("deleteTemplate")]
        public async Task<IActionResult> DeleteTemplate([FromQuery] string id)
        {
            await _logger.WriteLogAsync("INFO", "შაბლონის წაშლა დაიწყო", "deleteTemplate");

            if (!ObjectId.TryParse(id, out _))
                return BadRequest("Id-ის ფორმატი არასწორია");

            var success = await _generateFilesRepository.DeleteAsync(id);
            if (!success)
                return BadRequest($"შაბლონი ID-{id} ვერ წაიშალა");

            await _logger.WriteLogAsync("SUCCESS", $"შაბლონი {id} წაიშალა წარმატებით", "deleteTemplate");
            return Ok($"შაბლონი {id} წაიშალა წარმატებით");
        }

        // ====================== გენერაციის მეთოდები ======================

        [HttpPost("generateWordFile")]
        public async Task<IActionResult> GenerateWordFile([FromBody] GenerateFiles? response)
        {
            if (response == null)
                return BadRequest("მოთხოვნა ცარიელია");

            await _logger.WriteLogAsync("INFO", "ფაილის გენერაცია დაიწყო", "generateWordFile");

            try
            {
                var documentBytes = await Task.Run(() => GenerateWordDocument(response));
                var safeName = Regex.Replace(response.templateName ?? "output", @"[^a-zA-Z0-9_\-]", "");
                var fileName = (string.IsNullOrWhiteSpace(safeName) ? "output" : safeName) + ".docx";

                await _logger.WriteLogAsync("SUCCESS", $"Word ფაილი წარმატებით შეიქმნა: {fileName}", "generateWordFile");

                return File(documentBytes,
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    fileName);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"GenerateWordFile Exception: {ex.Message}", "generateWordFile");
                return StatusCode(500, "პრობლემა დაუკავშირდით დეველოპერს");
            }
        }

        [HttpPut("makeTemplateAsFavoriteOrNot")]
        public async Task<IActionResult> MakeTemplateAsFavouriteOrNot([FromBody] FavoriteProps response)
        {
            try
            {

            var data = await _generateFilesRepository.GetByIdAsync(response.id);
            data.isFavorite = response.fav;
            if(response.fav == true)
            {
                data.whenIsFavorited = DateTime.UtcNow;
            }

            await _generateFilesRepository.UpdateAsync(response.id, data);
                return Ok("ყველაფერი განახლდა წარმატებით");
            }catch
            {
                return BadRequest("იყო პრობლემა განახლების დროს");
            }
        }

        [HttpPost("generateWordFileNd")]
        public async Task<IActionResult> GenerateWordFileNd([FromBody] GenerateFilesNd? response)
        {
            if (response == null || string.IsNullOrEmpty(response.templateId))
                return BadRequest("მოთხოვნა არასწორია");

            await _logger.WriteLogAsync("INFO", "ფაილის გენერაცია (Nd) დაიწყო", "generateWordFileNd");

            try
            {
                var oldTemplate = await _generateFilesRepository.GetByIdAsync(response.templateId);
                if (oldTemplate?.templateState == null)
                    return BadRequest("შაბლონი ვერ მოიძებნა");

                // მონაცემების მომზადება
                ApplyQuestionaryAnswers(oldTemplate, response);
                ApplyPlaceholders(oldTemplate, response);
                ApplyTables(oldTemplate, response);

                // მძიმე გენერაცია background thread-ზე
                var documentBytes = GenerateWordDocument(oldTemplate);

                var safeName = Regex.Replace(response.templateName ?? "output", @"[^a-zA-Z0-9_\-]", "");
                var fileName = (string.IsNullOrWhiteSpace(safeName) ? "output" : safeName) + ".docx";

                await _logger.WriteLogAsync("SUCCESS", $"Word ფაილი წარმატებით შეიქმნა: {fileName}", "generateWordFileNd");

                return File(documentBytes,
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    fileName);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"GenerateWordFileNd Exception: {ex.Message}", "generateWordFileNd");
                return StatusCode(500, "პრობლემა დაუკავშირდით დეველოპერს");
            }
        }



        #region Helper Methods

        private byte[] GenerateWordDocument(GenerateFiles template)
        {
            using var memStream = new MemoryStream();

            using (var wordDoc = WordprocessingDocument.Create(memStream, WordprocessingDocumentType.Document, true))
            {
                var mainPart = wordDoc.AddMainDocumentPart();
                mainPart.Document = new Document(new Body());

                foreach (var section in template.templateState)
                {
                    if (section.children == null) continue;

                    foreach (var child in section.children)
                    {
                        if (IsQuestionary(child))
                        {
                            ProcessQuestionary(child, mainPart.Document.Body);
                        }
                        else
                        {
                            var paragraph = BuildParagraph(child);
                            mainPart.Document.Body.Append(paragraph);
                        }
                    }
                }

                mainPart.Document.Save();
            }

            return memStream.ToArray();
        }

        private void ApplyQuestionaryAnswers(GenerateFiles oldTemplate, GenerateFilesNd response)
        {
            foreach (var q in response.templateState.questionary)
            {
                var target = oldTemplate.templateState?[q.sectionIndex]
                    ?.children?[q.childIndex]
                    ?.textArea?[q.textAreaIndex]
                    ?.questionInnerValueChildren;

                if (target != null)
                {
                    target.choosedAnswer = q.choosedAnswer;

                    foreach (var item in q.placeholdersOfQuestionaries)
                    {
                        var inner = target.context?[item.contextId]
                            ?.answeredQuestionInner?[item.answeredQuestionInnerIndex]
                            ?.textArea?[item.answeredQuestionInnerIndexChildIndex];

                        if (inner != null)
                            inner.value = item.value;
                    }
                }
            }
        }

        private void ApplyPlaceholders(GenerateFiles oldTemplate, GenerateFilesNd response)
        {
            for (int i = 0; i < response.templateState.placeholders.Count; i++)
            {
                var p = response.templateState.placeholders[i];
                var answer = response.templateState.placeholdersAnswers[i];

                var target = oldTemplate.templateState?[p.sectionIndex]
                    ?.children?[p.childIndex]
                    ?.textArea?[p.textAreaIndex];

                if (target != null)
                    target.value = answer;
            }
        }

        private void ApplyTables(GenerateFiles oldTemplate, GenerateFilesNd response)
        {
            foreach (var table in response.templateState.tables)
            {
                var tableInner = oldTemplate.templateState?[table.sectionIndex]
                    ?.children?[table.childIndex]
                    ?.textArea?[0]?.tableInner;

                if (tableInner != null && table.innerValueIndex < tableInner.Count)
                {
                    tableInner[table.innerValueIndex].ChoosedAnswer = table.choosedAnswerIndex;
                }
            }
        }

        private bool IsQuestionary(templateStructureChildren child)
        {
            return child?.textArea?.Any(t => t?.type == "questionary") == true;
        }

        private void ProcessQuestionary(templateStructureChildren child, Body body)
        {
            if (child.textArea == null) return;

            foreach (var qa in child.textArea)
            {
                if (qa.questionInnerValueChildren?.context == null) continue;

                foreach (var context in qa.questionInnerValueChildren.context)
                {
                    if (context.questionAnswer == qa.questionInnerValueChildren.choosedAnswer)
                    {
                        foreach (var answered in context.answeredQuestionInner)
                        {
                            var paragraph = BuildParagraph(answered);
                            body.Append(paragraph);
                        }
                    }
                }
            }
        }

        private Paragraph BuildParagraph(templateStructureChildren child)
        {
            var paragraph = new Paragraph();
            var justification = new Justification
            {
                Val = child.justify?.ToLower() switch
                {
                    "center" => JustificationValues.Center,
                    "right" => JustificationValues.Right,
                    _ => JustificationValues.Left
                }
            };

            paragraph.AppendChild(new ParagraphProperties(justification));

            if (child.textArea != null)
            {
                foreach (var textArea in child.textArea)
                {
                    paragraph.Append(BuildRun(textArea));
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
                {
                    runProps.Color = new DocumentFormat.OpenXml.Wordprocessing.Color
                    {
                        Val = ConvertColorToHex(textArea.className.fontColor)
                    };
                }

                if (textArea.className.fontStyle?.bold == true) runProps.Bold = new Bold();
                if (textArea.className.fontStyle?.italic == true) runProps.Italic = new Italic();
                if (textArea.className.fontStyle?.underline == true)
                    runProps.Underline = new Underline { Val = UnderlineValues.Single };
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
                return "000000";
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
                return Color.Black;
            }
        }

        #endregion
    }
}




// Keep your DTOs if needed
public class GenerateFilesNd
    {
        public string templateName { get; set; }
        public TemplateState templateState { get; set; }
        public string templateId { get; set; }
}

public class SearchTemplatesProps {
    public string search { get; set; }
    public int downloadedTemplateNumber { get; set; }
    public int definedTemplateOnDownloadClick { get; set; }
    public string baseName { get; set; }
}

public class FirstDownloadProps
{
    public string baseName { get; set; }
    public int downloadedTemplateNumber { get; set; }
    public int definedTemplateOnDownloadClick { get; set; }
}

public class DownloadedTemplateNumber
{
    public int downloadedTemplateNumber { get; set; }
    public int definedTemplateOnDownloadClick { get; set; }
    public bool isClicked { get; set; }
}

public class TemplateState
    {


        public List<Questionaries> questionary { get; set; }
        public List<Placeholder> placeholders { get; set; }
        public List<string> placeholdersAnswers { get; set; }
        public List<Tables> tables { get; set; }
    }


    public class Placeholder
    {
        public string uuid { get; set; }
        public string questionName { get; set; }
        public int sectionIndex { get; set; }
        public int childIndex { get; set; }
        public int textAreaIndex { get; set; }
    }

    public class PlaceholdersOfQuestionaries
    {
        public int contextId { get; set; }
        public int answeredQuestionInnerIndex { get; set; }
        public int answeredQuestionInnerIndexChildIndex { get; set; }
        public string questionName { get; set; }
        public string value { get; set; }
    }

    public class Questionaries
    {
        public List<string> answers { get; set; } = new List<string>();
        public int childIndex { get; set; }
        public string choosedAnswer { get; set; }
        public List<PlaceholdersOfQuestionaries> placeholdersOfQuestionaries { get; set; } = new List<PlaceholdersOfQuestionaries>();
        public string questionName { get; set; }
        public int sectionIndex { get; set; }
        public int textAreaIndex { get; set; }
        public string uuid { get; set; }
    }

    public class Tables
    {
        public List<string> answers { get; set; } = new List<string>();
        public int choosedAnswerIndex { get; set; }
        public int childIndex { get; set; }
        public string choosedAnswer { get; set; }
        public int sectionIndex { get; set; }
        public int textAreaIndex { get; set; }
        public int innerValueIndex { get; set; }
        public string uuid { get; set; }
        public string connectedUuid { get; set; }
        public string questionName { get; set; }
    }

// Add other DTOs (TemplateState, etc.) if they are not already in Entities


public class FavoriteProps { 
    public string id { get; set; }
    public bool fav { get; set; }
}