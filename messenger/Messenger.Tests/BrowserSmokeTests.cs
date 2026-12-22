using Allure.Net.Commons.Attributes;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using Xunit;

namespace Messenger.Tests;

[AllureFeature("Browser client")]
public class BrowserSmokeTests
{
    [Fact]
    [Trait("Category", "Selenium")]
    [AllureStory("Login page renders")]
    public void WebClient_ShowsLoginForm()
    {
        var options = new ChromeOptions();
        options.AddArgument("--headless=new");
        options.AddArgument("--no-sandbox");
        options.AddArgument("--disable-dev-shm-usage");
        options.AddArgument("--window-size=1440,1000");

        using var driver = new ChromeDriver(options);
        var url = Environment.GetEnvironmentVariable("MESSENGER_WEB_URL") ?? "http://localhost:5148";
        driver.Navigate().GoToUrl(url);

        Assert.Contains("Messenger", driver.Title);
        Assert.True(driver.FindElement(By.Id("authForm")).Displayed);
        Assert.True(driver.FindElement(By.Id("googleLogin")).Displayed);
    }
}
