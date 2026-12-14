using Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer;
using Codeer.LowCode.Blazor.DataIO.Db;
using Codeer.LowCode.Blazor.DbAccess;
using Codeer.LowCode.Blazor.Designer;
using Codeer.LowCode.Blazor.SystemSettings;

namespace LowCodeApp.Designer
{
    public class DbAccessorFactory : IDbAccessorFactory
    {
        //楽楽販売のデータソースはコネクターが、それ以外は DbAccessor が受け持つ
        public IDbAccessor Create(DataSource[] dataSources)
            => new DbAccessor(dataSources) { Connectors = HanbaiDesignerInitializer.CreateConnectors(dataSources) };
    }
}
