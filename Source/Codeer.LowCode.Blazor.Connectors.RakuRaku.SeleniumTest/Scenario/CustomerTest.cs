using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject;
using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 顧客 (楽楽販売の顧客 DB・一覧画面設定 2001): 一覧・検索・並び替え・詳細・作成・更新・削除 (論理削除)・楽観ロックの競合。
/// 保存の結果はモックのデータで確かめる。テストごとにモックを初期データ (顧客 12 件。C009 は解約で削除日時あり) に戻す。
/// </summary>
public class CustomerTest
{
    IWebDriver _driver = default!;

    [SetUp]
    public void SetUp()
    {
        _driver = WebDriverManager.Driver;
        WebDriverManager.Mock.Mock.Reset();
        WebDriverManager.Navigate("/Main/Customer");
    }

    [TearDown]
    public void TearDown() => WebDriverManager.FailedCleanup();

    [Test]
    public void 一覧に楽楽販売の顧客が出て_論理削除した顧客は出ない()
    {
        var page = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 11);

        //既定の並びは Id の降順
        Codes(page).Is(Enumerable.Range(1, 12).Reverse().Where(e => e != 9).Select(e => $"C{e:000}").ToArray());
        var row = FindRow(page, "C001");
        row.CustomerName.Text.Is("架空商事株式会社");
        row.Region.Text.Is("東京");
        row.Credit.Text.Is("5,000,000");
        row.Status.Text.Is("取引中");
    }

    [Test]
    public void 顧客名の部分一致と取引状況で検索できる()
    {
        var page = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 11);

        page.Search.Fields.CustomerName.Text.Edit("架空");
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 2);
        Codes(page).Is("C007", "C001");

        WebDriverManager.Navigate("/Main/Customer");
        page = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 11);
        page.Search.Fields.Status.Select.Edit("休止");
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 2);
        Codes(page).Is("C012", "C004");
    }

    [Test]
    public void 見出しをクリックすると与信限度額で並び替わる()
    {
        var page = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => page.List.Items.Count == 11);
        var before = Codes(page);

        //昇順 (空の値は後ろ)
        SortBy("与信限度額");
        _driver.WaitUntil(() => !Codes(page).SequenceEqual(before));
        Codes(page).Is("C011", "C012", "C007", "C004", "C005", "C002", "C001", "C003", "C008", "C010", "C006");
        _driver.WaitUntil(() => FindRow(page, "C011").Credit.Text == "500,000");

        var ascending = Codes(page);

        //もう一度で降順 (空の値は前)
        SortBy("与信限度額");
        _driver.WaitUntil(() => Codes(page).SequenceEqual(Enumerable.Reverse(ascending)));
    }

    [Test]
    public void 詳細にこの顧客の受注が出る()
    {
        var detail = OpenDetail("C001");
        detail.CustomerName.Input.Text.Is("架空商事株式会社");
        detail.Credit.Input.Text.Is("5000000");
        _driver.WaitUntil(() => detail.Orders.Items.Count == 3);
        Enumerable.Range(0, 3).Select(i => detail.Orders.Items.GetItem(i).OrderNo.Text).Is("J-0014", "J-0002", "J-0001");
    }

    [Test]
    public void 作成_更新_削除が楽楽販売に反映される()
    {
        var mock = WebDriverManager.Mock;
        var code = "C-SEL-" + Guid.NewGuid().ToString("N")[..6];

        //作成
        _driver.AttachCustomerListPage().Create.Click();
        var create = _driver.AttachCustomerDetailPage().Detail;
        create.Code.Input.Edit(code);
        create.CustomerName.Input.Edit("Selenium 商事");
        create.Region.Input.Edit("横浜");
        create.Credit.Input.Edit("1000");
        create.Status.Select.Edit("取引中");
        create.SubmitButton.Submit.Click();

        var created = _driver.WaitUntil(() => mock.FindCustomer(code))!;
        mock.Value(created, "1002").Is("Selenium 商事");
        mock.Value(created, "1004").Is("横浜");
        mock.Value(created, "1005").Is("1000");
        mock.Value(created, "1007").Is("取引中");
        mock.Value(created, "1008").IsNull();

        //更新
        var update = OpenDetail(code);
        update.Credit.Input.Edit("2500");
        update.SubmitButton.Submit.Click();
        _driver.WaitUntil(() => mock.Value(created, "1005") == "2500");

        //削除 (論理削除: 削除日時を書く更新。楽楽販売のレコードは残り、一覧からは消える)
        WebDriverManager.Navigate("/Main/Customer");
        var list = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => list.List.Items.Count == 12);
        FindRow(list, code).Delete.Click();
        _driver.ClickMessageBoxButton(0);
        _driver.WaitUntil(() => mock.Value(created, "1008") != null);
        mock.FindCustomer(code).IsNotNull();
        WebDriverManager.Navigate("/Main/Customer");
        list = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => list.List.Items.Count == 11);
        Codes(list).Contains(code).IsFalse();
    }

    [Test]
    public void 開いている間に楽楽販売で更新されたレコードを保存すると競合のエラーになり上書きしない()
    {
        var mock = WebDriverManager.Mock;
        var record = mock.FindCustomer("C004")!;
        var detail = OpenDetail("C004");

        //画面で開いたあとに、別の人が楽楽販売で更新した (更新日時が進む)
        mock.UpdateOutside(record, "1004", "岐阜");
        detail.Credit.Input.Edit("999999");

        _driver.WaitErrorMessage(() => detail.SubmitButton.Submit.Click()).Contains("他のユーザーが更新しています").IsTrue();
        _driver.CloseErrorToasts();
        mock.Value(record, "1004").Is("岐阜");
        mock.Value(record, "1005").Is("1500000");
    }

    void SortBy(string header)
    {
        var th = _driver.WaitUntil(() => _driver.FindElements(By.CssSelector("[data-system='list-field'] th.sortable")).FirstOrDefault(e => e.Text.Trim().StartsWith(header, StringComparison.Ordinal)))!;
        ((IJavaScriptExecutor)_driver).ExecuteScript("arguments[0].click();", th);
        WebDriverManager.WaitLoading();
    }

    static CustomerListLayout FindRow(CustomerListPage page, string code)
    {
        var items = page.List.Items;
        for (var i = 0; i < items.Count; i++)
        {
            var row = items.GetItem(i);
            if (row.Code.Text == code) return row;
        }
        throw new AssertionException($"No row '{code}'.");
    }

    static List<string> Codes(CustomerListPage page)
        => Enumerable.Range(0, page.List.Items.Count).Select(i => page.List.Items.GetItem(i).Code.Text).ToList();

    //一覧から詳細を開く
    CustomerDetailLayout OpenDetail(string code)
    {
        WebDriverManager.Navigate("/Main/Customer");
        var page = _driver.AttachCustomerListPage();
        _driver.WaitUntil(() => page.List.Items.Count > 0 && Codes(page).Contains(code));
        FindRow(page, code).NavigateToDetail.Click();
        var detail = _driver.AttachCustomerDetailPage().Detail;
        _driver.WaitUntil(() => detail.Code.Input.Text == code);
        return detail;
    }
}
