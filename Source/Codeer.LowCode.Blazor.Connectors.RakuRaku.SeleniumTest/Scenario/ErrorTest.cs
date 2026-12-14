using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject;
using OpenQA.Selenium;
using RakuRaku.Mock;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 楽楽販売がエラーを返したときに画面に出る文言 (モックの障害の注入)。Web アプリは開発時 (Development) で動かしているので、コネクターの例外の原文が出る。
/// テストごとにモックを初期データに戻す (注入した障害も消える)。
/// </summary>
public class ErrorTest
{
    IWebDriver _driver = default!;

    [SetUp]
    public void SetUp()
    {
        _driver = WebDriverManager.Driver;
        WebDriverManager.Mock.Mock.Reset();
    }

    [TearDown]
    public void TearDown()
    {
        WebDriverManager.Mock.Mock.Reset();
        WebDriverManager.FailedCleanup();
    }

    [Test]
    public void 保存で楽楽販売の入力エラーが返ると_その文言が出て値は変わらない()
    {
        var mock = WebDriverManager.Mock;
        var record = mock.FindCustomer("C002")!;
        var detail = OpenCustomer("C002");
        detail.Credit.Input.Edit("123");

        mock.Mock.FailNext(new MockFault(MockFaultKind.ErrorEnvelope, 400) { PathContains = "apirecord/update" });
        var message = _driver.WaitErrorMessage(() => detail.SubmitButton.Submit.Click());
        TestContext.Out.WriteLine(message);
        message.Contains("RakuRaku Hanbai").IsTrue(message);
        message.Contains("障害の注入 (モック)").IsTrue(message);
        _driver.CloseErrorToasts();
        mock.Value(record, "1005").Is("3000000");
    }

    [Test]
    public void 保存で楽楽販売がサーバーエラーを返すと_その文言が出る()
    {
        var mock = WebDriverManager.Mock;
        var record = mock.FindCustomer("C003")!;
        var detail = OpenCustomer("C003");
        detail.Region.Input.Edit("神奈川");

        mock.Mock.FailNext(new MockFault(MockFaultKind.Status, 500) { PathContains = "apirecord/update" });
        var message = _driver.WaitErrorMessage(() => detail.SubmitButton.Submit.Click());
        TestContext.Out.WriteLine(message);
        message.Contains("RakuRaku Hanbai").IsTrue(message);
        message.Contains("500").IsTrue(message);
        _driver.CloseErrorToasts();
        mock.Value(record, "1004").Is("東京");
    }

    [Test]
    public void 一覧の読み出しでメンテナンス中の画面が返ると_エラーが出る()
    {
        var mock = WebDriverManager.Mock;
        mock.Mock.FailNext(new MockFault(MockFaultKind.Html, 200) { PathContains = "csvexport" });
        var message = _driver.WaitErrorMessage(() => WebDriverManager.Navigate("/Main/Customer"));
        TestContext.Out.WriteLine(message);
        message.Contains("RakuRaku Hanbai").IsTrue(message);
        _driver.CloseErrorToasts();

        //障害が去れば読める
        WebDriverManager.Navigate("/Main/Customer");
        var page = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 11);
    }

    CustomerDetailLayout OpenCustomer(string code)
    {
        WebDriverManager.Navigate("/Main/Customer");
        var page = _driver.AttachCustomerListPage();
        page.Search.Fields.CustomerName.Text.Edit(code == "C002" ? "見本製作所" : "試験電機");
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 1 && page.List.Items.GetItem(0).Code.Text == code);
        page.List.Items.GetItem(0).NavigateToDetail.Click();
        var detail = _driver.AttachCustomerDetailPage().Detail;
        _driver.WaitUntil(() => detail.Code.Input.Text == code);
        return detail;
    }
}
