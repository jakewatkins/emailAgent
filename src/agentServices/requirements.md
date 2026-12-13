# agentServices Requirements

agentServices is an asp.net web api that will be hosted in a docker container.  It will be implemented using .net 10 and C#
The following NuGet libraries will be used:
- Microsoft.Extensions.Configuration
- Microsoft.Extensions.Configuration.EnvironmentVariables
- Microsoft.Extensions.Configuration.Json
- Microsoft.Extensions.Logging
- Serilog
- Serilog.Sinks.NewRelic
- NewRelic
- NewRelic.Agent
- NewRelic.Agent.API
- NewRelic.LogEnrichers.Serilog
- Microsoft.Extensions.DependencyInjection
and whatever other libraries are needed

The docker container will have a container that maps a directory to data.  This directory will contains text files that represent lists of email addresses or domain names

## ListService API
The web api will have a list service.  the list service will have an end-point called IsInList that will take two parameters: listName and value that function declaration will look like:
public ListResult IsInList(string listName, string value)
ListResult's declaration will look like:
```
    public class ListResult {
        public bool Found {get;}
    }
```
listName and value wil be query parameters passed in the URL.
the files in the data directory will be {listName}.txt so spam-email-blacklist would map to the file spam-email-blacklist.txt
the files will contain one record per line
If listName contains the name of a list that is not found in the data directory the API will return an HTTP HRESULT of 404 NOT FOUND.
the service will do a case insensitive search for value so jake.watkins@gmail.com is the same as Jake.Watkins@gmail.com
The service will reread the file each time. this is terrible performance but for now we just want to get this running.  we'll setup caching in the next iteration
If the value is found in the listName file the API will return HTTP HRESULT 200 SUCCESS and the ListResult returned will have Found set to true.
If the value is not found in the listName file the API will return HTTP HRESULT 200 SUCCESS but the ListResult returned will have Found set to false.

## Authentication and security
- the api won't have any authentication at this time.  It will be running inside a local network and not accessible from the internet or outside parties.
- trim the listName parameter to avoid directory traversal attacks.  No dots (.) or slashes (/) allowed, just remove them, no errors.  If this results in an empty string, return an error - silly user.

## Docker Container Setup
The docker contain needs to have a volume called Data that the API will be able to access to get at the files.  The files will reside on the host computer.
In the docker compose we'll set an environment variable called DataDirectory that points to where the volume gets mapped inside the container
The container will expose the web-api on port 8050


## API / Error Handling
- use the route /api/list/isInList
- if listName or value are null or empty strings, return 400 Bad Request
- if DataDirectory doesnt exist, or isnt accessible log an error and return 500 errors for every request
- Use the HTTP GET method for isInList

## NewRelic
- the New Relic API Key and account number will be environment variables (secrets) that are loaded as a part of the docker compose startup using an .env file
- NEW_RELIC_LICENSE_KEY for the New Relic API Key.
- NEW_RELIC_ACCOUNT_ID for the New Relic Account.
- we want to use DEBUG for the logging level.  Again, this should probably be set as an environment variable so we can change it once the service has been stabilized
- LOG_LEVEL for the log level
- We'll also use NEW_RELIC_APP_NAME to specify an app name to make it easier to filter in New Relic.  We'll call the app "Digital Valet Services"



## Docker
- Use a multi-stage Dockerfile:                                                                                                                               
    - Build stage: mcr.microsoft.com/dotnet/sdk:10.0
    - Runtime stage: mcr.microsoft.com/dotnet/aspnet:10.0  
- for local dev we'll use a Data directory in the project
- add a health check endpoint (/api/health) that validates that the data directory exists, is accessible and contains files.  If any of that is false the health check should fail
- the health check will just return HTTP status codes (200 for good, 500 for bad)
- the health check will log errors so the admin can diagnose the issue using New Relic.
- Wire up Docker's HEALTHCHECK instruction to use our health check.
- use plain old HTTP for this.  Again, we're inside a secure network
- In docker compose we'll map 8050 out as well (8050:8050)

## Non-Functional
- for right now we don't have a caching strategy.  we'll accept this just to get the service up and running.
- make sure the .env file is ignored by git.  My default .gitignore file does, but worth checking.

## .env.example
the .env file will look like:
```
    NEW_RELIC_LICENSE_KEY=key
    NEW_RELIC_ACCOUNT_ID=accountID
```
we'll put the non-secret values in our docker-compose.yml file:
```
    LOG_LEVEL=DEBUG
    NEW_RELIC_APP_NAME=Digital-Valet-Services
    DataDirectory=app/Data
```
we'll call the service Digital-Valet-Services in the docker compose file


## Unit Tests
- There should be unit tests to validate that everything is working
- Use xUnit as the unit testing framework
- create a separate project for the unit tests
- Add a shell script that runs the build and then runs the tests if the build succeeds.
- do not use mocks, we want integration style unit tests.
    - for the controllers, use WebApplicationFactory for a full test harness
    - each test class gets its own isolated temp directory for DataDirectory; clean it up after the test class completes

### ListService.SanitizeListName tests
- valid names pass through unchanged (e.g. "spam-email-blacklist")
- dots are stripped (e.g. "my.list" -> "mylist")
- forward slashes are stripped (e.g. "foo/bar" -> "foobar")
- backslashes are stripped (e.g. "foo\bar" -> "foobar")
- a name that becomes empty after stripping returns empty string

### ListService.Search tests
- returns true when value is found (exact match)
- returns true when value is found (case-insensitive match)
- returns false when value is not in the file
- returns null when the list file does not exist

### ListController.IsInList tests
- returns 200 with Found=true when value is in the list
- returns 200 with Found=false when value is not in the list
- returns 404 when the list file does not exist
- returns 400 when listName is null or empty
- returns 400 when value is null or empty
- returns 400 when listName becomes empty after sanitization (e.g. listName="...")

### HealthController.Check tests
- returns 200 when DataDirectory exists and contains at least one file
- returns 500 when DataDirectory does not exist
- returns 500 when DataDirectory exists but contains no files
