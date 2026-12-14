using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 顧客別の受注 (受注の件数を 顧客 × 状態 でクロス集計し、件数の多い 5 社を出す。楽楽販売は集計しないので、コネクターが行を読んでアプリの側で数える)。
/// モックの初期データでは、受注が多いのは 架空商事株式会社 (3 件)・見本製作所 (2 件)・試験電機株式会社 (2 件) で、ほかは 1 件。
/// </summary>
public class OrdersByCustomerTest
{
    IWebDriver _driver = default!;

    [SetUp]
    public void SetUp()
    {
        _driver = WebDriverManager.Driver;
        WebDriverManager.Mock.Mock.Reset();
    }

    [TearDown]
    public void TearDown() => WebDriverManager.FailedCleanup();

    [Test]
    public void 顧客と状態のクロス集計に件数の多い顧客が出る()
    {
        WebDriverManager.Navigate("/");
        _driver.WaitUntil(() => _driver.FindElements(By.LinkText("顧客別の受注")).FirstOrDefault())!.Click();
        WebDriverManager.WaitLoading();

        var table = _driver.WaitUntil(() => _driver.FindElement(By.CssSelector("[data-name='Orders'] table")));
        _driver.WaitUntil(() => table.Text.Contains("架空商事株式会社"));
        TestContext.Out.WriteLine(table.Text);

        var text = table.Text;
        foreach (var name in new[] { "架空商事株式会社", "見本製作所", "試験電機株式会社" }) text.Contains(name).IsTrue(name);
        //架空商事株式会社の受注 3 件はどれも完了
        var row = _driver.FindElements(By.CssSelector("[data-name='Orders'] table tr")).First(e => e.Text.Contains("架空商事株式会社"));
        row.Text.Contains("3").IsTrue(row.Text);
        foreach (var status in new[] { "完了", "進行中", "見積中" }) text.Contains(status).IsTrue(status);
    }
}
