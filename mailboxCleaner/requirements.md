# Mailbox cleanup

I need a tool that will clean out my mailboxes by deleting the emails that have been downloaded and stored in the temp directory.
The tool will take command line parameters that will provide the path to the email json file containing the emails to be cleaned up.
```
mailboxCleaner /Users/jakewatkins/temp/jakewguerillaprogrammercom-20260829081108.json
```
the mailboxCleaner tool will be written using C# and .NET 9
the tool will open the email JSON file and process each email in the JSON array.  It will call the emailService delete method for each email.

the schema for the emails in the JSON files is as follows:
```
[
  {
    "id": "AQMkADAwATIwMTAwAC0wMWEwLTU1ADliLTAwAi0wMAoARgAAAwkP3fWKizpKp6JExvjcz1sHAGPMiRTXw2JDld2NQ8ZsVXgAAAIBDAAAAGPMiRTXw2JDld2NQ8ZsVXgACJRxjtQAAAA=",
    "service": "Outlook",
    "from": "newsletter@e.tirerack.com",
    "to": [
      "runsincirclesscreaming@msn.com"
    ],
    "cc": [],
    "bcc": [],
    "sentDateTime": "2025-12-11T21:01:12",
    "subject": "Make Every Mile Merrier",
    "body": "snippped for brevity",
    "attachments": []
  },
  {
    "id": "AQMkADAwATIwMTAwAC0wMWEwLTU1ADliLTAwAi0wMAoARgAAAwkP3fWKizpKp6JExvjcz1sHAGPMiRTXw2JDld2NQ8ZsVXgAAAIBDAAAAGPMiRTXw2JDld2NQ8ZsVXgACJRxjtUAAAA=",
    "service": "Outlook",
    "from": "Promotions@my.pizzahut.com",
    "to": [
      "runsincirclesscreaming@msn.com"
    ],
    "cc": [],
    "bcc": [],
    "sentDateTime": "2025-12-11T21:20:07",
    "subject": "$7 Pizza. $7 Wings. $7 Sides. All in one menu!\uD83C\uDF89",
    "body": "Your holiday party hack is in here...vPQwZLQ-3D-3D\u0022 alt=\u0022\u0022 width=\u00221\u0022 height=\u00221\u0022 border=\u00220\u0022 style=\u0022height:1px!important; width:1px!important; border-width:0!important; margin-top:0!important; margin-bottom:0!important; margin-right:0!important; margin-left:0!important; padding-top:0!important; padding-bottom:0!important; padding-right:0!important; padding-left:0!important\u0022\u003E \u003C/body\u003E\u003C/html\u003E",
    "attachments": []
  }
]
```
tests/EmailServices.Api.Tests is a C# project that contains unit tests for the email services API. tests/EmailServices.Api.Tests/Integration/RetrieveAndDeleteIntegrationTests.cs contains integration tests for retrieving and deleting emails, ensuring that the email cleanup tool interacts correctly with the email services API.  We will use this service to delete emails.

settings for mailboxCleaner:
- Serilog configuration
- deleteEmail
- testMode

deleteEmail is used to configure the email service endpoint and the method to call for deleting emails.
if testMode is set to 1 then the tool will only delete 5 emails.  Otherwise, it will attempt to delete all emails.
Serilog configuration is used to set up logging for the tool.
deleteEmail specifies the endpoint of the email service for deleting emails.

values:
archivePath: /Users/jakewatkins/temp
deleteEmail: http://fairladyz.local:5005/api/v1/emails
testMode: 1

the settings will be stored in a json configuration file and loaded using Microsoft's nuget package for configuration, typically Microsoft.Extensions.Configuration.Json.  The settings file will be kept in the same directory as the executing application and be called settings.json

process:
    - open email JSON file
    - foreach email in JSON array:
        - print email service name and email subject
        - delete email using deleteEmail url (http delete method)
        - update the audit file with the result of the deletion attempt immediately after each deletion to ensure accuracy even if the tool is interrupted
        - if testMode = 1 then stop after deleting 5 emails
    - close email JSON file


- if the email JSON file cannot be found: print an error message and exit
- if the email JSON file cannot be opened: print an error message and exit
- if the email JSON file cannot be read: print an error message and exit
- if the email JSON file is not a valid JSON array print an error message and exit
- if the email JSON file is valid JSON but the array contains 0 elements: print a message indicating no emails to process and exit
- if the email service fails to delete an email use structured logging to capture the error details and continue with the next email
- print a message at the beginning showing how many emails will be processed
- as each email is deleted print a '.'.  if an error occurs while deleting the email print an '!'.
- keep count of successfully deleted emails and failed deletions and print the results at the end.
- perform the deletions sequentially, one email at a time.  Don't care how long it takes.
- the web-service for deleting emails does not require authentication or authorization.
- the web-service for deleting emails requires the service and user email address as query parameters (ie service=<service>&userEmail=<userEmail>)
- the email JSON files will only contain emails from a single mail box/email service.
- when exiting as a result of errors - return an error result code for the OS, otherwise return a success code.
- if the tool is able to delete some of the emails but has a few failures, return a success code but log the number of failed deletions
- get the userEmail parameter from the first element of the to array in the JSON
- the the deleteEmail URL lacks a trailing slash, append one.
- the tool will put the id from the email at the end of the deleteEmail URL when making the HTTP DELETE request.  For example, if the deleteEmail URL is http://fairladyz.local:5005/api/v1/emails and the email id is 123, the full URL for the DELETE request will be http://fairladyz.local:5005/api/v1/emails/123.
- use Polly or a similar library to implement retry logic for HTTP requests in case of transient failures.  make 3 retry attempts before failing.  Only retry transient network and 5xx errors.

- create a file next to the email json file that uses the same name but appends -deleted.json to keep track of successfully deleted emails. This will be an audit file.  In the audit file create a json record for each email that gets deleted, the record will have the email id and whether the deletion was successful.  the structure will be:
```json
[
  {
    "id": "123",
    "deleted": true
  },
  {
    "id": "124",
    "deleted": false
  }
]
```
- if the audit file is present, read it and use its contents to determine which emails have already been successfully deleted, so that the tool does not attempt to delete them again.
- If the tool attempts to delete an email that the API says is already gone (e.g., the API returns a 404 Not Found), the tool should treat this as a Success (it's gone!) and automatically add
       that ID to the audit file.
- The audit file should be updated immediately after each deletion attempt to ensure that the record is accurate even if the tool is interrupted.
- In test mode, skip over emails that have already been successfully deleted and only attempt to delete emails not already in the audit file.
- if an email in the audit file failed to be deleted previously, the tool should attempt to delete it again.

Email service swagger:
```
{
  "openapi": "3.0.1",
  "info": {
    "title": "Email Services API",
    "version": "v1"
  },
  "paths": {
    "/api/v1/emails": {
      "get": {
        "tags": [
          "EmailServices.Api"
        ],
        "operationId": "GetEmails",
        "parameters": [
          {
            "name": "service",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "userEmail",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "count",
            "in": "query",
            "required": true,
            "schema": {
              "type": "integer",
              "format": "int32"
            }
          }
        ],
        "responses": {
          "200": {
            "description": "Success"
          }
        }
      }
    },
    "/api/v1/emails/{emailId}": {
      "delete": {
        "tags": [
          "EmailServices.Api"
        ],
        "operationId": "DeleteEmail",
        "parameters": [
          {
            "name": "emailId",
            "in": "path",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "service",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "userEmail",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          }
        ],
        "responses": {
          "200": {
            "description": "Success"
          }
        }
      }
    },
    "/api/v1/emails/{emailId}/move": {
      "put": {
        "tags": [
          "EmailServices.Api"
        ],
        "operationId": "MoveEmail",
        "parameters": [
          {
            "name": "emailId",
            "in": "path",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "service",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "userEmail",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          },
          {
            "name": "folder",
            "in": "query",
            "required": true,
            "schema": {
              "type": "string"
            }
          }
        ],
        "responses": {
          "200": {
            "description": "Success"
          }
        }
      }
    }
  },
  "components": { }
}
```
