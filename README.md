# Infinitesimal
Infinitesimal is a Source Generator that turns up the ASP.NET minimal APIs to 11. Let's see how terse we can make this without losing too much functionality. This was made in a span of a couple of hours so there are bound to be bugs and PR's are welcomed.

```C#
InfinitesimalWebApp.Run(args);

[HttpGet] static string Greet() => "This app is Infinitesimal!";
```

# How to use
- Create a new ASP.NET Core Project (.NET 10 or newer)

  ```dotnet new web```
- Add the Infinitesimal NuGet Package

  ```dotnet add package Infinitesimal```

- Update the ```Program.cs``` with
  ```C#
  InfinitesimalWebApp.Run(args);

  [HttpGet("/")] static string Greet() => "This app is Infinitesimal!";
  ```
- Run the project

  ```dotnet run```

# Alternatively...
Can also be used with Minimal APIs as follows:
```C#
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapFunctions();
app.Run();

[HttpGet] static string Greet() => "This app is Infinitesimal!";
```

# Even more terse...
Can also be used as a C# single file app. Create an ```app.cs``` with
```C#
#:sdk Microsoft.NET.Sdk.Web
#:package Infinitesimal@*
#:property PublishAot=false

InfinitesimalWebApp.Run(args);

[HttpGet] static string Greet() => "This app is Infinitesimal!";
```
and run it with ```dotnet run app.cs```

Have a look at the [app.cs](app.cs) in this repo for a bigger example.
