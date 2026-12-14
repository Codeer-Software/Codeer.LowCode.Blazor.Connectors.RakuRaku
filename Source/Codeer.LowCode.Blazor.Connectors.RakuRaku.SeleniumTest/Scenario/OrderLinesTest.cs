using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject;
using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 受注の明細 (楽楽販売の受注 DB の明細つきの一覧画面設定 2102): 明細の表示・行の変更・行の追加・競合。
/// 明細は親のレコードの 1 つの列 (行の JSON の配列) で、行モジュール (OrderLine) の一覧で編集する。行を消すことはできない (削除のボタンを置かない)。
/// テストごとにモックを初期データ (J-0001 に 2 行・J-0004 に 3 行・J-0007 に 1 行) に戻す。
/// </summary>
public class OrderLinesTest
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
    public void 詳細に楽楽販売の明細が出る()
    {
        var detail = OpenDetail("J-0004");
        _driver.WaitUntil(() => detail.Lines.Items.Count == 3);
        var first = detail.Lines.Items.GetItem(0);
        first.Product.Input.Text.Is("検査用センサー");
        first.Quantity.Input.Text.Is("10");
        first.UnitPrice.Input.Text.Is("68000");
        first.Code.Input.Text.Is("D-0003");
        detail.Lines.Items.GetItem(2).Product.Input.Text.Is("配線一式");
        //行を消すボタンは無い
        detail.Lines.Element.FindElements(By.CssSelector("[data-system='delete']")).Count.Is(0);
    }

    [Test]
    public void 明細の行の変更と追加が楽楽販売に反映される()
    {
        var mock = WebDriverManager.Mock;
        var record = mock.FindOrder("J-0001")!;

        //変更: 1 行目の数量
        var detail = OpenDetail("J-0001");
        _driver.WaitUntil(() => detail.Lines.Items.Count == 2);
        detail.Lines.Items.GetItem(0).Quantity.Input.Edit("6");
        detail.SubmitButton.Submit.Click();
        _driver.WaitUntil(() => mock.DetailValues(record, "1202")[0] == "6");
        mock.DetailValues(record, "1201").Is("事務机 (幅 1200)", "袖机");
        mock.DetailValues(record, "1202").Is("6", "2");

        //追加: 3 行目
        var add = OpenDetail("J-0001");
        _driver.WaitUntil(() => add.Lines.Items.Count == 2);
        add.Lines.Create.Click();
        _driver.WaitUntil(() => add.Lines.Items.Count == 3);
        var line = add.Lines.Items.GetItem(2);
        line.Product.Input.Edit("書類棚");
        line.Quantity.Input.Edit("1");
        line.UnitPrice.Input.Edit("30000");
        line.Code.Input.Edit("D-SEL1");
        add.SubmitButton.Submit.Click();
        _driver.WaitUntil(() => mock.DetailValues(record, "1201").Count == 3);
        mock.DetailValues(record, "1201").Is("事務机 (幅 1200)", "袖机", "書類棚");
        mock.DetailValues(record, "1203")[2].Is("30000");
        mock.DetailValues(record, "1204").Is("D-0001", "D-0002", "D-SEL1");

        //読み直すと 3 行
        var reopened = OpenDetail("J-0001");
        _driver.WaitUntil(() => reopened.Lines.Items.Count == 3);
        reopened.Lines.Items.GetItem(2).Product.Input.Text.Is("書類棚");
    }

    [Test]
    public void 明細のない受注に行を足せる()
    {
        var mock = WebDriverManager.Mock;
        var record = mock.FindOrder("J-0002")!;
        var detail = OpenDetail("J-0002");
        detail.Lines.Items.Count.Is(0);
        detail.Lines.Create.Click();
        _driver.WaitUntil(() => detail.Lines.Items.Count == 1);
        var line = detail.Lines.Items.GetItem(0);
        line.Product.Input.Edit("椅子");
        line.Quantity.Input.Edit("3");
        detail.SubmitButton.Submit.Click();
        _driver.WaitUntil(() => mock.DetailValues(record, "1201").Count == 1);
        mock.DetailValues(record, "1201").Is("椅子");
        mock.DetailValues(record, "1202").Is("3");
    }

    [Test]
    public void 開いている間に楽楽販売で更新された受注の明細を保存すると競合のエラーになる()
    {
        var mock = WebDriverManager.Mock;
        var record = mock.FindOrder("J-0007")!;
        var detail = OpenDetail("J-0007");
        _driver.WaitUntil(() => detail.Lines.Items.Count == 1);

        mock.UpdateOutside(record, "1102", "別の経路で更新");
        detail.Lines.Items.GetItem(0).Quantity.Input.Edit("20");

        _driver.WaitErrorMessage(() => detail.SubmitButton.Submit.Click()).Contains("他のユーザーが更新しています").IsTrue();
        _driver.CloseErrorToasts();
        mock.Value(record, "1102").Is("別の経路で更新");
        mock.DetailValues(record, "1202").Is("15");
    }

    OrderWithLinesDetailLayout OpenDetail(string orderNo)
    {
        WebDriverManager.Navigate("/Main/OrderWithLines");
        var page = _driver.AttachOrderWithLinesListPage();
        _driver.WaitUntil(() => page.List.Items.Count > 0);
        page.Search.Fields.OrderNo.Text.Edit(orderNo);
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 1 && page.List.Items.GetItem(0).OrderNo.Text == orderNo);
        page.List.Items.GetItem(0).NavigateToDetail.Click();
        var detail = _driver.AttachOrderWithLinesDetailPage().Detail;
        _driver.WaitUntil(() => detail.OrderNo.Input.Text == orderNo);
        return detail;
    }
}
