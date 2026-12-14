using Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject;
using OpenQA.Selenium;
using RakuRaku.Mock;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Scenario;

/// <summary>
/// 受注の詳細から楽楽精算のプロジェクト マスタへ登録する見本 (Example の Order.mod.cs → SeisanProjectController → 楽楽精算のモック)。
/// 予約して状況を照会すると完了が出ること・予約の結果が分からないとき (受け付けた後で接続が切れる) は送り直さずに楽楽精算の画面で確かめるよう出すこと。
/// テストごとに楽楽販売と楽楽精算のモックを初期データに戻す。
/// </summary>
public class SeisanTest
{
    IWebDriver _driver = default!;

    [SetUp]
    public void SetUp()
    {
        _driver = WebDriverManager.Driver;
        WebDriverManager.Mock.Mock.Reset();
        WebDriverManager.Mock.Seisan.Reset();
    }

    [TearDown]
    public void TearDown()
    {
        WebDriverManager.Mock.Seisan.Reset();
        WebDriverManager.FailedCleanup();
    }

    [Test]
    public void 受注を楽楽精算のプロジェクトに予約し_状況を照会すると完了が出る()
    {
        var seisan = WebDriverManager.Mock.Seisan;
        var detail = OpenDetail("J-0004");
        detail.IsButtonShown("SeisanStatusButton").IsFalse();

        detail.SeisanReserveButton.Button.Click();
        _driver.WaitUntil(() => detail.SeisanResult.Label.Text.Contains("予約しました"));
        TestContext.Out.WriteLine(detail.SeisanResult.Label.Text);
        detail.SeisanResult.Label.Text.Contains("J-0004").IsTrue();
        //プロジェクト マスタ (masterId 4) に、受注番号と件名の 1 行の CSV (MS932)
        MockSeisanImportProcess process;
        lock (seisan.Sync) process = seisan.ImportProcesses.Values.Single();
        process.MasterId.Is(4);
        Ms932(process.Content).Is("プロジェクトコード,プロジェクト名\r\nJ-0004,検査装置の部品\r\n");
        //同じ画面からはもう一度予約できない
        detail.SeisanReserveButton.Button.Element.Enabled.IsFalse();

        //モックは 1 回目の照会では取込待ち、2 回目に取り込んで完了
        detail.SeisanStatusButton.Button.Click();
        _driver.WaitUntil(() => detail.SeisanResult.Label.Text.Contains("取込待ち"));
        detail.SeisanStatusButton.Button.Click();
        _driver.WaitUntil(() => detail.SeisanResult.Label.Text.Contains("取込が完了しました"));
        TestContext.Out.WriteLine(detail.SeisanResult.Label.Text);
        detail.SeisanResult.Label.Text.Contains("取り込めた件数 1").IsTrue();
        lock (seisan.Sync) seisan.Masters[4]["J-0004"][1].Is("検査装置の部品");
        WebDriverManager.Mock.SeisanRequestCount("/csvimport").Is(3);
    }

    [Test]
    public void 予約の結果が分からないときは送り直さずに楽楽精算の画面で確かめるよう出す()
    {
        var seisan = WebDriverManager.Mock.Seisan;
        //楽楽精算は予約を受け付けたが、応答の前に接続が切れる
        seisan.FailNext(new MockApiFault(MockApiFaultKind.AbortAfterProcessing, PathContains: "/csvimport"));
        var detail = OpenDetail("J-0005");

        detail.SeisanReserveButton.Button.Click();
        _driver.WaitUntil(() => detail.SeisanResult.Label.Text.Contains("結果を受け取れませんでした"));
        TestContext.Out.WriteLine(detail.SeisanResult.Label.Text);
        detail.SeisanResult.Label.Text.Contains("楽楽精算の画面で").IsTrue();
        //送り直していない (予約は 1 回だけ届いた) し、この画面からはもう一度予約できない
        WebDriverManager.Mock.SeisanRequestCount("/csvimport").Is(1);
        lock (seisan.Sync) seisan.ImportProcesses.Count.Is(1);
        detail.SeisanReserveButton.Button.Element.Enabled.IsFalse();
        detail.IsButtonShown("SeisanStatusButton").IsFalse();
    }

    static string Ms932(byte[] content)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(932).GetString(content);
    }

    OrderDetailLayout OpenDetail(string orderNo)
    {
        WebDriverManager.Navigate("/Main/Order");
        var page = _driver.AttachOrderListPage();
        _driver.WaitUntil(() => page.List.Items.Count > 0);
        page.Search.Fields.OrderNo.Text.Edit(orderNo);
        page.Search.Search.Click();
        _driver.WaitUntil(() => page.List.Items.Count == 1 && page.List.Items.GetItem(0).OrderNo.Text == orderNo);
        page.List.Items.GetItem(0).NavigateToDetail.Click();
        var detail = _driver.AttachOrderDetailPage().Detail;
        _driver.WaitUntil(() => detail.OrderNo.Input.Text == orderNo);
        return detail;
    }
}
