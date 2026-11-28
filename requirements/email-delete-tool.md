# email delete tool

I need a commandline tool that can delete emails using my email services api (swagger endpoint is here: http://fairladyz.local:5005/swagger/index.html).
The tool will take the following parameters:
email id (required)
email address (required)
email service (required, options: gmail, outlook)

the tool will do an HTTP DELETE request to http://fairladyz.local:5005/api/emails/{emailId}?emailAddress={emailAddress}&emailService={emailService} to delete the email with the specified id, address, and service. The tool should handle any errors that may occur during the request and provide appropriate feedback to the user.

## Clarifications
- no auth needed for the API
- no confirmation prompted needed.
- if successful print - email deleted successfully
- if error occurs print - error deleting email: {error message}
- only gmail and outlook, if invalid email service provided print - invalid email service. valid options are: gmail, outlook.
