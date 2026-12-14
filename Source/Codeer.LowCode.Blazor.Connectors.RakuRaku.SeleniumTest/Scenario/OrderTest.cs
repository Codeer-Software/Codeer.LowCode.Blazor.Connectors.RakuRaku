using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject;
using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 受注 (楽楽販売の受注 DB・一覧画面設定 2101): 一覧のページング (10 件ずつ・受注日の降順)・リンク越しの顧客名 (表示と検索)・
/// 詳細のリンクと計算の項目 (税込金額)・更新・削除 (楽楽販売のレコードを消す)。テストごとにモックを初期データ (受注 15 件) に戻す。
/// </summary>
public class OrderTest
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
    public void 一覧は受注日の降順で10件ずつページングし_リンク越しの顧客名が出る()
    {
        WebDriverManager.Navigate("/Main/Order");
        var page = _driver.AttachOrderListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 10);
        OrderNos(page).Is(Enumerable.Range(6, 10).Reverse().Select(e => $"J-{e:0000}").ToArray());
        var first = page.List.Items.GetItem(0);
        first.CustomerName.Text.Is("見本製作所");
        first.Amount.Text.Is("360,000");

        //2 ページ目は残りの 5 件。顧客の無い受注 (顧客 ID 999) の顧客名は空
        page.List.Pager.Next.Click();
        WebDriverManager.WaitLoading();
        _driver.WaitUntil(() => page.List.Items.Count == 5 && OrderNos(page)[0] == "J-0005");
        OrderNos(page).Is("J-0005", "J-0004", "J-0003", "J-0002", "J-0001");

        page.List.Pager.Previous.Click();
        WebDriverManager.WaitLoading();
        _driver.WaitUntil(() => page.List.Items.Count == 10 && OrderNos(page)[0] == "J-0015");
        Rows(page).Single(e => e.OrderNo.Text == "J-0013").CustomerName.Text.Is(string.Empty);
    }

    [Test]
    public void リンク越しの顧客名で検索できる()
    {
        WebDriverManager.Navigate("/Main/Order");
        var page = _driver.AttachOrderListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 10);
        page.Search.Fields.CustomerName.Text.Edit("試験電機");
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 2);
        OrderNos(page).Is("J-0005", "J-0004");
        Rows(page).All(e => e.CustomerName.Text == "試験電機株式会社").IsTrue();
    }

    [Test]
    public void 詳細にリンクの顧客と計算の項目が出て_更新が楽楽販売に反映される()
    {
        var mock = WebDriverManager.Mock;
        var detail = OpenDetail("J-0004");
        _driver.WaitUntil(() => detail.Customer.Input.Text == "試験電機株式会社");
        detail.Amount.Input.Text.Is("980000");
        _driver.WaitUntil(() => detail.TaxIncluded.ReadOnlyText.Text == "1,078,000");

        detail.Title.Input.Edit("検査装置の部品 (追加)");
        detail.Amount.Input.Edit("1000000");
        detail.Status.Select.Edit("完了");
        detail.SubmitButton.Submit.Click();
        var record = mock.FindOrder("J-0004")!;
        _driver.WaitUntil(() => mock.Value(record, "1104") == "1000000");
        mock.Value(record, "1102").Is("検査装置の部品 (追加)");
        mock.Value(record, "1107").Is("完了");
        //書かない列 (顧客 ID・受注日) はそのまま
        mock.Value(record, "1103").Is("3");
        mock.Value(record, "1105").Is("2026-02-02");

        //計算の項目は楽楽販売が計算し直す
        var reopened = OpenDetail("J-0004");
        _driver.WaitUntil(() => reopened.TaxIncluded.ReadOnlyText.Text == "1,100,000");
    }

    [Test]
    public void 削除すると楽楽販売のレコードが消える()
    {
        var mock = WebDriverManager.Mock;
        mock.FindOrder("J-0006").IsNotNull();
        var page = Search("J-0006");
        page.List.Items.GetItem(0).Delete.Click();
        _driver.ClickMessageBoxButton(0);
        _driver.WaitUntil(() => mock.FindOrder("J-0006") == null);
        mock.RequestCount("apirecord/delete").Is(1);
    }

    static List<OrderListLayout> Rows(OrderListPage page)
        => Enumerable.Range(0, page.List.Items.Count).Select(i => page.List.Items.GetItem(i)).ToList();

    static List<string> OrderNos(OrderListPage page) => Rows(page).Select(e => e.OrderNo.Text).ToList();

    OrderListPage Search(string orderNo)
    {
        WebDriverManager.Navigate("/Main/Order");
        var page = _driver.AttachOrderListPage();
        _driver.WaitUntil(() => page.List.Items.Count > 0);
        page.Search.Fields.OrderNo.Text.Edit(orderNo);
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 1 && page.List.Items.GetItem(0).OrderNo.Text == orderNo);
        return page;
    }

    OrderDetailLayout OpenDetail(string orderNo)
    {
        var page = Search(orderNo);
        page.List.Items.GetItem(0).NavigateToDetail.Click();
        var detail = _driver.AttachOrderDetailPage().Detail;
        _driver.WaitUntil(() => detail.OrderNo.Input.Text == orderNo);
        return detail;
    }
}
