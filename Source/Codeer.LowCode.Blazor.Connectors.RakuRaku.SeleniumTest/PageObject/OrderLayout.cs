using Codeer.LowCode.Blazor.SeleniumDrivers;
using OpenQA.Selenium;
using Selenium.StandardControls;
using Selenium.StandardControls.PageObjectUtility;
using Selenium.StandardControls.TestAssistant.GeneratorToolKit;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject
{
    //受注 (Example/Design/Modules/Order.mod.json)。顧客は顧客 ID の列のリンク
    public class OrderDetailLayout : ComponentBase
    {
        public TextFieldDriver OrderNo => this.GetField("OrderNo").Wait();
        public TextFieldDriver Title => this.GetField("Title").Wait();
        public LinkFieldDriver<CustomerListLayout, CustomerSearchLayout> Customer => this.GetField("Customer").Wait();
        public NumberFieldDriver Amount => this.GetField("Amount").Wait();
        public NumberFieldDriver TaxIncluded => this.GetField("TaxIncluded").Wait();
        public SelectFieldDriver Status => this.GetField("Status").Wait();
        public SubmitButtonFieldDriver SubmitButton => this.GetField("SubmitButton").Wait();
        //楽楽精算のプロジェクト マスタへの登録 (Example/Design/Modules/Order.mod.cs)
        public ButtonFieldDriver SeisanReserveButton => this.GetField("SeisanReserveButton").Wait();
        public ButtonFieldDriver SeisanStatusButton => this.GetField("SeisanStatusButton").Wait();
        public LabelFieldDriver SeisanResult => this.GetField("SeisanResult").Wait();

        /// <summary>そのフィールドのボタンが画面に出ているか (IsVisible が false なら描画されない)。</summary>
        public bool IsButtonShown(string fieldName)
            => Element.FindElements(By.CssSelector($"[data-name='{fieldName}'] button")).Any(e => e.Displayed);

        public OrderDetailLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderDetailLayout(ElementFinder finder) => finder.Find<OrderDetailLayout>();
    }

    public class OrderListLayout : ListLayoutBase
    {
        public IWebElement OrderNo => this.GetField("OrderNo").Wait().Find();
        public IWebElement Title => this.GetField("Title").Wait().Find();
        /// <summary>リンク越しの項目 (顧客の顧客名) のセル。</summary>
        public IWebElement CustomerName => this.GetField("Customer.CustomerName").Wait().Find();
        public IWebElement Amount => this.GetField("Amount").Wait().Find();

        public OrderListLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderListLayout(ElementFinder finder) => finder.Find<OrderListLayout>();
    }

    public class OrderSearchLayout : ComponentBase
    {
        public TextFieldSearchDriver OrderNo => this.GetField("OrderNo").Wait();
        public TextFieldSearchDriver CustomerName => this.GetField("Customer.CustomerName").Wait();

        public OrderSearchLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderSearchLayout(ElementFinder finder) => finder.Find<OrderSearchLayout>();
    }

    public class OrderDetailPage : DetailPage<OrderDetailLayout>
    {
        public OrderDetailPage(IWebDriver driver) : base(driver) { }
    }

    public class OrderListPage : ListPage<OrderListLayout, OrderSearchLayout>
    {
        public OrderListPage(IWebDriver driver) : base(driver) { }
    }

    public static class OrderPageExtensions
    {
        [PageObjectIdentify(UrlCompareType.Contains, "/Order/")]
        public static OrderDetailPage AttachOrderDetailPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.Contains, "/Order/");
            return new OrderDetailPage(driver);
        }

        [PageObjectIdentify(UrlCompareType.IgnoreQueryEndsWith, "/Order")]
        public static OrderListPage AttachOrderListPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.IgnoreQueryEndsWith, "/Order");
            return new OrderListPage(driver);
        }
    }
}
