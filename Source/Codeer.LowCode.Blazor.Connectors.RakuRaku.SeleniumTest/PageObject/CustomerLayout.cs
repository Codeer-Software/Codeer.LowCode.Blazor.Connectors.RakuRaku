using Codeer.LowCode.Blazor.SeleniumDrivers;
using OpenQA.Selenium;
using Selenium.StandardControls;
using Selenium.StandardControls.PageObjectUtility;
using Selenium.StandardControls.TestAssistant.GeneratorToolKit;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject
{
    //顧客 (Example/Design/Modules/Customer.mod.json)
    public class CustomerDetailLayout : ComponentBase
    {
        public TextFieldDriver Code => this.GetField("Code").Wait();
        public TextFieldDriver CustomerName => this.GetField("CustomerName").Wait();
        public TextFieldDriver Region => this.GetField("Region").Wait();
        public NumberFieldDriver Credit => this.GetField("Credit").Wait();
        public SelectFieldDriver Status => this.GetField("Status").Wait();
        public ListFieldDriver<CustomerOrderListLayout> Orders => this.GetField("Orders").Wait();
        public SubmitButtonFieldDriver SubmitButton => this.GetField("SubmitButton").Wait();

        public CustomerDetailLayout(IWebElement element) : base(element) { }

        public static implicit operator CustomerDetailLayout(ElementFinder finder) => finder.Find<CustomerDetailLayout>();
    }

    //顧客の詳細の「この顧客の受注」(受注の ForCustomer の一覧)
    public class CustomerOrderListLayout : ListLayoutBase
    {
        public IWebElement OrderNo => this.GetField("OrderNo").Wait().Find();

        public CustomerOrderListLayout(IWebElement element) : base(element) { }

        public static implicit operator CustomerOrderListLayout(ElementFinder finder) => finder.Find<CustomerOrderListLayout>();
    }

    public class CustomerListLayout : ListLayoutBase
    {
        public IWebElement Code => this.GetField("Code").Wait().Find();
        public IWebElement CustomerName => this.GetField("CustomerName").Wait().Find();
        public IWebElement Region => this.GetField("Region").Wait().Find();
        public IWebElement Credit => this.GetField("Credit").Wait().Find();
        public IWebElement Status => this.GetField("Status").Wait().Find();

        public CustomerListLayout(IWebElement element) : base(element) { }

        public static implicit operator CustomerListLayout(ElementFinder finder) => finder.Find<CustomerListLayout>();
    }

    public class CustomerSearchLayout : ComponentBase
    {
        public TextFieldSearchDriver CustomerName => this.GetField("CustomerName").Wait();
        public SelectFieldSearchDriver Status => this.GetField("Status").Wait();

        public CustomerSearchLayout(IWebElement element) : base(element) { }

        public static implicit operator CustomerSearchLayout(ElementFinder finder) => finder.Find<CustomerSearchLayout>();
    }

    public class CustomerDetailPage : DetailPage<CustomerDetailLayout>
    {
        public CustomerDetailPage(IWebDriver driver) : base(driver) { }
    }

    public class CustomerListPage : ListPage<CustomerListLayout, CustomerSearchLayout>
    {
        public CustomerListPage(IWebDriver driver) : base(driver) { }
    }

    public static class CustomerPageExtensions
    {
        [PageObjectIdentify(UrlCompareType.Contains, "/Customer/")]
        public static CustomerDetailPage AttachCustomerDetailPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.Contains, "/Customer/");
            return new CustomerDetailPage(driver);
        }

        [PageObjectIdentify(UrlCompareType.IgnoreQueryEndsWith, "/Customer")]
        public static CustomerListPage AttachCustomerListPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.IgnoreQueryEndsWith, "/Customer");
            return new CustomerListPage(driver);
        }
    }
}
