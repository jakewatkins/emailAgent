# mail Router

## Description
mailRouter loads the email files and processes each email in the file with the following steps:
    1. Classifies the email
        First it calls agentServices ListService passing it the sender's email address (the from field will be stripped of any display name and angle brackets).  The service will return the classification or null
        If ListService returns null, mailRouter asks it again with only the sender's domain (matchDomain) and uses the first match, which is the most specific.  The sender's address is not saved, because the domain entry already covers it.
        If neither the address nor the domain is listed, mailRouter will use an LLM to classify the email using a prompt that includes the email's subject and body.  The subject and body will be stripped of any HTML tags or other markup prior to being sent to the LLM. The LLM will return a classification which mailRouter will use for the next step.
            Except for the 'other' classification, the new classification will be saves in the ListService for future use.
    2. Using the email's classification, the mailRouter will look up the appropriate service URL to process the email
    3. mailRouter will post the entire email JSON to the service URL and log the response

mailRouter will be scheduled to run as a part of the Digital Valet.  First the emailAgent task will run and retrieve new emails from my email accounts and save them as json files in /Users/jakewatkins/temp.  Then mailRouter will run and process the new email files.  After processing, the email files will be moved to an archive directory.  The emailAgent and mailRouter tasks will be scheduled to run hourly via as launchAgent plist files on macos.

## Project details/structure
mailRouter will be go in the root of the solution in a directory called mailRouter.
Use .NET 10 and C#.  It will be a console application.  The project will reference the Microsoft.Extensions.Configuration and Microsoft.Extensions.Logging NuGet packages for configuration management and logging, as well as the Serilog and Serilog.Extensions.Logging packages for logging.  It will also reference the System.Net.Http package for making HTTP requests to the ListService and the email processing services.
mailRouter will be setup to use New Relic and Serilog for logging and telemetry.  It will log the processing of each email, including the classification and the response from the service that processes the email.
Initially there will be a lot of emails to process, but the process will run several times a day so the size of batches will go down rapidly.
Make use of Microsoft.Extensions.Configuration for configuration management.  The configuration will include the AgentServicesUrl, LLMServiceUrl, model, promptTemplate, and the classification routing configuration.
Make use of Microsoft.Extensions.Logging and Serilog for logging.  Log the processing of each email, including the classification and the response from the service that processes the email.

## agentServices ListService
mailRouter will use these methods of the ListService:
Classify([FromQuery] string? value) - value is the sender's email address.  This will return the classification for the sender or null if there is no classification for that sender. This is an http get method.
matchDomain([FromQuery] string? domain) - domain is the part of the sender's email address after the '@'.  This will return the domain entries that cover it, most specific first. This is an http get method.  See list-service-by-domain.md.
addToClassification([FromQuery] string value, [FromQuery] string classification) - value is the sender's email address and classification is the classification to save for that sender.  This will save the classification for the sender in the ListService. This is an http post method.


## mailRouter Classification routing configuration
The following json is how mailRouter will map classification to urls (these are examples, actual classifications will be determined later):
[
    { "classification": "personal", "url": "http://localhost:3001/email" },
    { "classification": "spam", "url": "http://localhost:3003/email" },
    { "classification": "other", "url": "http://localhost:3004/email" },
    { "classification": "default", "url": "http://localhost:3004/email" }
]
In the case where there is no matching classification, mailRouter will use the url for the 'default' classification.  If there is no 'default' classification, mailRouter will log an error and skip processing the email.
The services that will process the emails will be implemented in N8N or as ASP.net web APIs.  They'll take the email JSON as input./

## Mail Router configuration
The configuration will live in `appsettings.json` in the project root. The following is the structure:

```json
{
  "MailRouter": {
    "EmailDirectory": "/Users/jakewatkins/temp",
    "ArchiveDirectory": "/Users/jakewatkins/temp/archive",
    "AgentServicesUrl": "http://fairladyz.local:8050/api/list/",
    "LLMServiceUrl": "http://lanevo.local:9080/v1",
    "LLMModel": "gemma-4-26b-a4b-it-UD-MLX-4bit",
    "PromptTemplate": "Classify the following email into one of the following categories: [spam, shopping, news, personal, recruiting, other]. Email subject: {{subject}}. Email body: {{body}}",
    "Routes": [
      { "classification": "personal", "url": "http://localhost:3001/email" },
      { "classification": "spam", "url": "http://localhost:3003/email" },
      { "classification": "other", "url": "http://localhost:3004/email" },
      { "classification": "default", "url": "http://localhost:3004/email" }
    ]
  },
  "NewRelic": {
    "LicenseKey": "your_new_relic_license_key",
    "AppName": "mailRouter"
  },
  "Serilog": {
    "MinimumLevel": "Information",
    "WriteTo": [
      { "Name": "Console" },
      { "Name": "File", "Args": { "path": "logs/mailRouter-.log", "rollingInterval": "Day" } }
    ]
  }
}
```

The LLM is hosted by a service that provides a ChatGPT/Ollama compatible API. No token is needed. The prompt will use handlebars-style `{{subject}}` and `{{body}}` placeholders. The response from the LLM will be a single word that is the classification of the email.


## Implementation Details

### NuGet packages
- `Microsoft.Extensions.Configuration` + `Microsoft.Extensions.Configuration.Json` — appsettings.json loading
- `Microsoft.Extensions.Logging` — logging abstractions
- `Serilog` + `Serilog.Extensions.Logging` + `Serilog.Settings.Configuration` + `Serilog.Sinks.Console` + `Serilog.Sinks.File` — structured logging
- `NewRelic.Agent.Api` — New Relic telemetry
- `HtmlAgilityPack` — HTML stripping from email bodies before LLM classification
- `System.Net.Http` (built-in) — HTTP calls to AgentServices, LLM, and routing targets

No OpenAI SDK is needed — the LLM endpoint is called directly via `HttpClient` using the OpenAI-compatible chat completions format (`POST /v1/chat/completions`).

### Input file discovery
mailRouter will process all `*.json` files found in `EmailDirectory`. Files are processed one at a time in filesystem order. After all emails in a file are successfully dispatched, the file is moved to `ArchiveDirectory`. If `ArchiveDirectory` does not exist it will be created.

### AgentServices URL construction
Based on the base URL `http://fairladyz.local:8050/api/list/`:
- **Lookup**: `GET {AgentServicesUrl}classify?value={encodedEmailAddress}` — returns the classification as a plain string, or an empty/null body if not found (HTTP 200 with empty body, or HTTP 404)
- **Domain lookup**: `GET {AgentServicesUrl}matchDomain?domain={domain}` — returns `{ "message": null, "matches": [{ "domain": "...", "classification": "..." }] }`; `matches` is empty if not found
- **Save**: `POST {AgentServicesUrl}addToClassification?value={encodedEmailAddress}&classification={classification}` — no request body required

Email addresses must be URL-encoded when used as query parameters.

### HTML stripping
Use `HtmlAgilityPack` to parse and strip HTML from the email body before sending to the LLM. If the body does not appear to contain HTML, pass it through as-is. Truncate the plain-text body to 4000 characters before including in the prompt to avoid overwhelming the LLM context.

### LLM response normalization
Trim and lowercase the LLM response. Take only the first word if the model returns extra text. If the result does not match a known classification, treat it as `other`.

### Error handling
| Failure | Behavior |
|---------|----------|
| AgentServices unreachable or returns error | Log a warning, fall through to the next step (domain lookup, then LLM classification) |
| LLM unreachable or returns error | Log an error, classify as `other` |
| No matching route and no `default` route | Log an error, skip the email, continue processing |
| Downstream routing service returns non-2xx | Log the status code and response body as an error, continue to next email |
| Email file is malformed JSON | Log an error, skip the file, do not move it to archive |
| `addToClassification` call fails | Log a warning, continue — failure to save does not block routing |

### Processing order
Emails within each file are processed sequentially. The LLM is a shared local resource — parallel calls are avoided to prevent overloading it.

## Email JSON Format
Here is an example of the email json format that will be in the files in /Users/jakewatkins/temp:
[
  {
    "id": "19e4c3b01386e1fe",
    "service": "Gmail",
    "from": "Chip Summerall \u003Chowdy@callmilestone.com\u003E",
    "to": [
      "jake.watkins@gmail.com"
    ],
    "cc": [],
    "bcc": [],
    "sentDateTime": "2026-05-21T15:29:50-05:00",
    "subject": "(1) Unused Credit: $399 duct cleaning",
    "body": "\u003C!DOCTYPE html PUBLIC \u0022-//W3C//DTD XHTML 1.0 Transitional //EN\u0022 \u0022http://www.w3.org/TR/xhtml1/DTD/xhtml1-transitional.dtd\u0022\u003E\u003Chtml xmlns=\u0022http://www.w3.org/1999/xhtml\u0022 xmlns:o=\u0022urn:schemas-microsoft-com:office:office\u0022 xmlns:v=\u0022urn:schemas-microsoft-com:vml\u0022 lang=\u0022en\u0022\u003E\u003Chead\u003E\r\n    \u003Ctitle\u003E(1) Unused Credit: $399 duct cleaning\u003C/title\u003E\r\n    \u003Cmeta property=\u0022og:title\u0022 content=\u0022(1) Unused Credit: $399 duct cleaning\u0022\u003E\r\n    \u003Cmeta name=\u0022twitter:title\u0022 content=\u0022(1) Unused Credit: $399 duct cleaning\u0022\u003E\r\n    \r\n    \r\n    \r\n\u003Cmeta name=\u0022x-apple-disable-message-reformatting\u0022\u003E\r\n\u003Cmeta http-equiv=\u0022Content-Type\u0022 content=\u0022text/html; charset=UTF-8\u0022\u003E\r\n\u003Cmeta http-equiv=\u0022X-UA-Compatible\u0022 content=\u0022IE=edge\u0022\u003E\r\n\u003Cmeta name=\u0022viewport\u0022 content=\u0022width=device-width, initial-scale=1.0\u0022\u003E\r\n\u003Cstyle\u003E\r\na.cta_button{-moz-box-sizing:content-box !important;-webkit-box-sizing:content-box !important;box-sizing:content-box !important;vertical-align:middle}.hs-breadcrumb-menu{list-style-type:none;margin:0px 0px 0px 0px;padding:0px 0px 0px 0px}.hs-breadcrumb-menu-item{float:left;padding:10px 0px 10px 10px}.hs-breadcrumb-menu-divider:before{content:\u0027\u203A\u0027;padding-left:10px}.hs-featured-image-link{border:0}.hs-featured-image{float:right;margin:0 0 20px 20px;max-width:50%}@media (max-width: 568px){.hs-featured-image{float:none;margin:0;width:100%;max-width:100%}}.hs-screen-reader-text{clip:rect(1px, 1px, 1px, 1px);height:1px;overflow:hidden;position:absolute !important;width:1px}\r\n\u003C/style\u003E\r\n\u003C!-- $$__SECOND_PASS_CSS_HEAD__$$ --\u003E\r\n    \u003C!--[if gte mso 9]\u003E\r\n  \u003Cxml\u003E\r\n    \u003Co:OfficeDocumentSettings\u003E\r\n      \u003Co:AllowPNG/\u003E\r\n      \u003Co:PixelsPerInch\u003E96\u003C/o:PixelsPerInch\u003E\r\n    \u003C/o:OfficeDocumentSettings\u003E\r\n    \u003Cw:WordDocument xmlns:w=\u0022urn:schemas-microsoft-com:office:word\u0022\u003E\r\n      \u0",
    "attachments": []
  },
  {
    "id": "19e4c3c7a05fd481",
    "service": "Gmail",
    "from": "AllSides \u003Cmailinglist@allsides.com\u003E",
    "to": [
      "\u003Cjake.watkins@gmail.com\u003E"
    ],
    "cc": [],
    "bcc": [],
    "sentDateTime": "2026-05-21T15:31:26-05:00",
    "subject": "Survey: What\u2019s the bias of these media outlets?",
    "body": "\u003C!doctype html\u003E\r\n\u003Chtml xmlns=\u0022http://www.w3.org/1999/xhtml\u0022 xmlns:v=\u0022urn:schemas-microsoft-com:vml\u0022 xmlns:o=\u0022urn:schemas-microsoft-com:office:office\u0022\u003E\r\n    \u003Chead\u003E\r\n        \u003C!-- NAME: SELL PRODUCTS --\u003E\r\n        \u003C!--[if gte mso 15]\u003E\r\n        \u003Cxml\u003E\r\n            \u003Co:OfficeDocumentSettings\u003E\r\n            \u003Co:AllowPNG/\u003E\r\n            \u003Co:PixelsPerInch\u003E96\u003C/o:PixelsPerInch\u003E\r\n            \u003C/o:OfficeDocumentSettings\u003E\r\n        \u003C/xml\u003E\r\n        \u003C![endif]--\u003E\r\n        \u003Cmeta charset=\u0022UTF-8\u0022\u003E\r\n        \u003Cmeta http-equiv=\u0022X-UA-Compatible\u0022 content=\u0022IE=edge\u0022\u003E\r\n        \u003Cmeta name=\u0022viewport\u0022 content=\u0022width=device-width, initial-scale=1\u0022\u003E\r\n        \u003Ctitle\u003ESurvey: What\u2019s the bias of these media outlets?\u003C/title\u003E\r\n\r\n    \u003Cstyle type=\u0022text/css\u0022\u003E\r\n\t\tp{\r\n\t\t\tmargin:10px 0;\r\n\t\t\tpadding:0;\r\n\t\t}\r\n\t\ttable{\r\n\t\t\tborder-collapse:collapse;\r\n\t\t}\r\n\t\th1,h2,h3,h4,h5,h6{\r\n\t\t\tdisplay:block;\r\n\t\t\tmargin:0;\r\n\t\t\tpadding:0;\r\n\t\t}\r\n\t\timg,a img{\r\n\t\t\tborder:0;\r\n\t\t\theight:auto;\r\n\t\t\toutline:none;\r\n\t\t\ttext-decoration:none;\r\n\t\t}\r\n\t\tbody,#bodyTable,#bodyCell{\r\n\t\t\theight:100%;\r\n\t\t\tmargin:0;\r\n\t\t\tpadding:0;\r\n\t\t\twidth:100%;\r\n\t\t}\r\n\t\t.mcnPreviewText{\r\n\t\t\tdisplay:none !important;\r\n\t\t}\r\n\t\t#outlook a{\r\n\t\t\tpadding:0;\r\n\t\t}\r\n\t\timg{\r\n\t\t\t-ms-interpolation-mode:bicubic;\r\n\t\t}\r\n\t\ttable{\r\n\t\t\tmso-table-lspace:0pt;\r\n\t\t\tmso-tableE",
    "attachments": []
  }
]
