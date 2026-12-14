using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Harness;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject;
using OpenQA.Selenium;
using Selenium.StandardControls;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 自動保存 (AutoSubmitField) と明細キーで指す明細を同じモジュールに置いたときに、実際にどうなるか。
/// Example/Design の写しの OrderWithLines から楽観ロック (自動保存では使えない) を外して AutoSubmitField を置いた Web アプリを、このテストだけで別に起動する
/// (楽楽販売のモックはシナリオで共有のもの)。
/// 自動保存は保存の後にレコードを読み直さず、明細の行の変更の状態も残る (次の自動保存でも明細を全部送り直す) ので、
/// 足した行は明細キーを持たないまま送り直され、コネクターが「今の行が無い = 行の削除」として書く前に断る (行は二重にならない)。
/// </summary>
[NonParallelizable]
public class AutoSubmitLinesTest
{
    AppServer? _server;
    IWebDriver? _driver;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _server = await AppServer.StartAsync(WebDriverManager.Mock.ConnectionString, AddAutoSubmit);
        _driver = WebDriverManager.CreateChrome();
        _driver.Url = _server.BaseUrl;
        _driver.AttachLoginForm().Login("admin", "admin");
        _driver.WaitUntil(() => !_driver.Url.Contains("login.html", StringComparison.OrdinalIgnoreCase));
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _driver?.Quit();
        _driver?.Dispose();
        _server?.Dispose();
    }

    [SetUp]
    public void SetUp() => WebDriverManager.Mock.Mock.Reset();

    [TearDown]
    public void TearDown() => WebDriverManager.FailedCleanup(_driver, _server);

    [Test]
    public void 足した行は次の自動保存で明細キーなしで送り直され_書く前に断られて行は二重にならない()
    {
        var driver = _driver!;
        var mock = WebDriverManager.Mock;
        var record = mock.FindOrder("J-0002")!;
        var detail = OpenDetail(driver, "J-0002");
        detail.Lines.Items.Count.Is(0);

        //行を足して品名を入れる (自動保存の待ちの間に入れるので、1 回の自動保存で送られる)
        detail.Lines.Create.Click();
        driver.WaitUntil(() => detail.Lines.Items.Count == 1);
        var line = detail.Lines.Items.GetItem(0);
        Leave(line.Product.Input, "椅子");
        driver.WaitUntil(() => mock.DetailValues(record, "1201").Count == 1);
        mock.DetailValues(record, "1201").Is("椅子");
        var updates = mock.RequestCount("apirecord/update");

        //同じ行の数量を直す: 画面の行は明細キーを持たないので、コネクターは「足した行が無い = 行を消す」として断る
        var message = driver.WaitErrorMessage(() => Leave(line.Quantity.Input, "3"));
        TestContext.Out.WriteLine(message);
        message.Contains("cannot be removed").IsTrue(message);
        message.Contains("reload the record").IsTrue(message);
        driver.CloseErrorToasts();

        //親の項目だけを直しても、明細は送り直される (行の変更の状態が残っている) ので同じく断られる
        var again = driver.WaitErrorMessage(() => Leave(detail.Title.Input, "自動保存の確認"));
        again.Contains("cannot be removed").IsTrue(again);
        driver.CloseErrorToasts();

        //楽楽販売には書いていない: 行は 1 つ (二重にならない)・数量と件名は変わらない
        mock.RequestCount("apirecord/update").Is(updates);
        mock.DetailValues(record, "1201").Is("椅子");
        mock.DetailValues(record, "1202").Is(new string?[] { null });
        mock.Value(record, "1102").Is("椅子の追加発注");

        //読み直せば明細キーを持つので、続きを保存できる
        var reopened = OpenDetail(driver, "J-0002");
        driver.WaitUntil(() => reopened.Lines.Items.Count == 1);
        Leave(reopened.Lines.Items.GetItem(0).Quantity.Input, "3");
        driver.WaitUntil(() => mock.DetailValues(record, "1202")[0] == "3");
        mock.DetailValues(record, "1201").Is("椅子");
    }

    //入力してからフォーカスを外す (値は入力欄を離れたときに入り、自動保存の待ちが始まる)
    static void Leave(TextBoxDriver box, string text)
    {
        box.Edit(text);
        box.Element.SendKeys(Keys.Tab);
    }

    //OrderWithLines: 楽観ロックを外し、自動保存 (AutoSubmitField。待ちは長め) をレイアウトに置く
    static async Task AddAutoSubmit(string designDirectory)
    {
        var path = Path.Combine(designDirectory, "Modules", "OrderWithLines.mod.json");
        var module = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        var fields = module["Fields"]!.AsArray();
        fields.Remove(fields.Single(e => e!["Name"]!.GetValue<string>() == "OptimisticLocking"));
        fields.Add(new JsonObject
        {
            ["DelayMilliseconds"] = 1500,
            ["Name"] = "AutoSubmit",
            ["TypeFullName"] = "Codeer.LowCode.Blazor.Repository.Design.AutoSubmitFieldDesign",
        });
        module["DetailLayouts"]![""]!["Layout"]!["Rows"]!.AsArray().Add(new JsonObject
        {
            ["Columns"] = new JsonArray(new JsonObject
            {
                ["Layout"] = new JsonObject
                {
                    ["FieldName"] = "AutoSubmit",
                    ["Name"] = "",
                    ["TypeFullName"] = "Codeer.LowCode.Blazor.Repository.Design.FieldLayoutDesign",
                },
            }),
        });
        await File.WriteAllTextAsync(path, module.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    OrderWithLinesDetailLayout OpenDetail(IWebDriver driver, string orderNo)
    {
        WebDriverManager.Navigate(driver, _server!.BaseUrl, "/Main/OrderWithLines");
        var page = driver.AttachOrderWithLinesListPage();
        driver.WaitUntil(() => page.List.Items.Count > 0);
        page.Search.Fields.OrderNo.Text.Edit(orderNo);
        page.Search.Search.Click();
        driver.WaitUntil(() => page.List.Items.Count == 1 && page.List.Items.GetItem(0).OrderNo.Text == orderNo);
        page.List.Items.GetItem(0).NavigateToDetail.Click();
        var detail = driver.AttachOrderWithLinesDetailPage().Detail;
        driver.WaitUntil(() => detail.OrderNo.Input.Text == orderNo);
        return detail;
    }
}
