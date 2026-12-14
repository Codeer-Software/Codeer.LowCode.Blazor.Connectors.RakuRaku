using Codeer.LowCode.Blazor.SeleniumDrivers;
using OpenQA.Selenium;
using Selenium.StandardControls;
using Selenium.StandardControls.PageObjectUtility;
using Selenium.StandardControls.TestAssistant.GeneratorToolKit;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.PageObject
{
    //受注の明細 (Example/Design/Modules/OrderWithLines.mod.json)。明細は行モジュール OrderLine の一覧 (列 Lines の JSON の配列)
    public class OrderWithLinesDetailLayout : ComponentBase
    {
        public TextFieldDriver OrderNo => this.GetField("OrderNo").Wait();
        public TextFieldDriver Title => this.GetField("Title").Wait();
        public ListFieldDriver<OrderLineListLayout> Lines => this.GetField("Lines").Wait();
        public SubmitButtonFieldDriver SubmitButton => this.GetField("SubmitButton").Wait();

        public OrderWithLinesDetailLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderWithLinesDetailLayout(ElementFinder finder) => finder.Find<OrderWithLinesDetailLayout>();
    }

    //明細の行 (Example/Design/Modules/OrderLine.mod.json)
    public class OrderLineListLayout : ListLayoutBase
    {
        public TextFieldDriver Product => this.GetField("Product").Wait();
        public NumberFieldDriver Quantity => this.GetField("Quantity").Wait();
        public NumberFieldDriver UnitPrice => this.GetField("UnitPrice").Wait();
        public TextFieldDriver Code => this.GetField("Code").Wait();

        public OrderLineListLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderLineListLayout(ElementFinder finder) => finder.Find<OrderLineListLayout>();
    }

    public class OrderWithLinesListLayout : ListLayoutBase
    {
        public IWebElement OrderNo => this.GetField("OrderNo").Wait().Find();

        public OrderWithLinesListLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderWithLinesListLayout(ElementFinder finder) => finder.Find<OrderWithLinesListLayout>();
    }

    public class OrderWithLinesSearchLayout : ComponentBase
    {
        public TextFieldSearchDriver OrderNo => this.GetField("OrderNo").Wait();

        public OrderWithLinesSearchLayout(IWebElement element) : base(element) { }

        public static implicit operator OrderWithLinesSearchLayout(ElementFinder finder) => finder.Find<OrderWithLinesSearchLayout>();
    }

    public class OrderWithLinesDetailPage : DetailPage<OrderWithLinesDetailLayout>
    {
        public OrderWithLinesDetailPage(IWebDriver driver) : base(driver) { }
    }

    public class OrderWithLinesListPage : ListPage<OrderWithLinesListLayout, OrderWithLinesSearchLayout>
    {
        public OrderWithLinesListPage(IWebDriver driver) : base(driver) { }
    }

    public static class OrderWithLinesPageExtensions
    {
        [PageObjectIdentify(UrlCompareType.Contains, "/OrderWithLines/")]
        public static OrderWithLinesDetailPage AttachOrderWithLinesDetailPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.Contains, "/OrderWithLines/");
            return new OrderWithLinesDetailPage(driver);
        }

        [PageObjectIdentify(UrlCompareType.IgnoreQueryEndsWith, "/OrderWithLines")]
        public static OrderWithLinesListPage AttachOrderWithLinesListPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.IgnoreQueryEndsWith, "/OrderWithLines");
            return new OrderWithLinesListPage(driver);
        }
    }
}
