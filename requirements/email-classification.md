# Email Classification

I'm creating an overall email processing system for Digital Valet.  The system will work by having emailAgent download all of the emails from my accounts and saving them in json files.  One json file per email account.  The next step will be a processor that processes the emails in the files one at a time.  It will first classify the email and then it will dispatch the email to th appropriate workflow.
The email classification system first tries to classify emails by the sender's email address.  It does this in 2 steps:
1 - call AgentServices (/Users/jakewatkins/source/projects/DigitalValet/src/agentServices/src/AgentServices/agentServices.sln) passing it the email address.  If the address is found the classification is returneed.
2 - If the email address is not found the system will prompt an LLM to classify the email.
Once the email is classified it is dispatched to the appropriate workflow.  The workflow will then process the email and take the appropriate actions.

In order for all of this to work we need to create the files that contain emails that match the classifications.  The files will be added to agentServices data.
The name of the file is the classification.  In the file is one email address per line.

I need a script that will process the existing email files in /Users/jakewatkins/temp (jakewatkinsgmailcom-20260527123111.json, jakewguerillaprogrammercom-20260527123204.json, RunsInCirclesScreamingmsncom-20260527123239.json) and classify each email in them.
I want to create the classification files for the following classifications:
    spam
    shopping
    news
    personal
    recruiting
    other

the prompt for the LLM will be:

```
Classify the following email into exactly one category. Respond with ONLY a single word from this list: [spam, shopping, news, personal, recruiting, other].

Category definitions:
- spam: unsolicited bulk email, phishing attempts, or unwanted promotions
- shopping: purchase confirmations, shipping updates, deals, sales, or marketing from retail or e-commerce companies
- news: newsletters or digests from news organizations, media outlets, blogs, or content publishers
- personal: email from a real individual you know — friends, family, or colleagues; NOT automated emails from companies or services
- recruiting: job offers, recruiter outreach, LinkedIn job alerts, or hiring-related emails
- other: automated service notifications (security codes, account alerts, social media activity, billing, shipping, tech alerts), or anything that does not clearly fit the above categories

Email Subject: {email_subject}
Email content: {email_body}
```

Category definitions were added after initial testing revealed the LLM was over-firing on `news` (treating any informational email as news) and `personal` (treating any email addressed directly to the user as personal, including automated service notifications).

Additionally I want to create a data file that contains each unique email address, a count of how many times it was found and a list of classifications for it. it will look like:
offers@e-offers.dominos.com, 5, shopping
reply@e.vans.com, 3, spam
PetSmart@mail.petsmart.com, 10, spam
newsletter@parlermailer.com, 2, news
noor@arohatechnologies.com, 1, recruiting
watkinsaa99@gmail.com, 20, personal

# project structure
- Place project in ./tools/emailClassifier
- Use python and related libraries for the script.  Use pip for dependency management and create a requirements.txt file.
- Put category files in /Users/jakewatkins/source/projects/emailAgent/data
- name category files after the classifications with a .txt extension (e.g. spam.txt, shopping.txt, news.txt, personal.txt, recruiting.txt, other.txt)
- the email address data file will be called emailAddressData.csv and will also be in /Users/jakewatkins/source/projects/emailAgent/data


# rules
- email addresses should only go in 1 category file.  If emails from the same address could go in move than one, categorize it as other.
    - for the email address data file, list all of the classifications that were found for the email address in the classifications field.  This will allow us to see which email addresses are causing confusion and may need to be added to the agentServices data.
# LLM end point
We have an ollama/chatgpt compatible endpoing running at http://lanevo.local:9080/v1 with the model "Gemma 4 26B A4B MLX" to perform the classifications.

# implementation details

## dependencies (requirements.txt)
- `openai` — used to call the ollama endpoint via its OpenAI-compatible API. Configure with `base_url="http://lanevo.local:9080/v1"` and a dummy `api_key` (ollama does not require one; pass `"ollama"` or any non-empty string).
- `beautifulsoup4` + `lxml` — strip HTML from email bodies before sending to the LLM. Use `BeautifulSoup(body, "lxml").get_text(separator=" ")` to get clean plain text.

## from field parsing
The `from` field may be in any of these formats:
- `"Name <address@domain.com>"` — extract with `email.utils.parseaddr()` from the Python standard library
- `"<address@domain.com>"` — same
- `"address@domain.com"` — bare address

Always lowercase the extracted address before use to avoid treating the same address as distinct entries.

## LLM response normalization
The LLM may return the category with unexpected casing, punctuation, or trailing whitespace. Normalize the response with `.strip().lower()` before comparing against the valid category list `[spam, shopping, news, personal, recruiting]`. If the response does not match a valid category after normalization, treat it as `other`.

## emailAddressData.csv format
Columns: `address, count, classifications`
- `classifications` is a pipe-separated list of every distinct category seen for that address (e.g. `shopping|spam`). If only one category was ever returned, it is listed alone (e.g. `shopping`).
- Addresses with more than one distinct classification in the `classifications` field are the ones that end up in `other.txt`.

Example rows:
```
offers@e-offers.dominos.com, 5, shopping
reply@e.vans.com, 3, spam|shopping
PetSmart@mail.petsmart.com, 10, spam
newsletter@parlermailer.com, 2, news
```

## script processing order
1. Read all three JSON files and build a per-address record: `{address: {count, set_of_classifications}}`
2. For each unique email address across all files, run LLM classification on each individual email it appears in (subject + stripped body).
3. After all emails are processed, resolve each address to its final category:
   - Single classification seen → use that category
   - Multiple classifications seen → `other`
4. Write category `.txt` files (one address per line).
5. Write `emailAddressData.csv`.


# email json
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
