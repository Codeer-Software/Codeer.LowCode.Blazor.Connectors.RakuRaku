using Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer;
using Codeer.LowCode.Blazor.Designer;
using Codeer.LowCode.Blazor.Extras.Designer;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace LowCodeApp.Designer;

public partial class App : DesignerApp
{
    protected override void OnStartup(StartupEventArgs e)
    {
        //DB への接続 (楽楽販売のデータソースは DbAccessorFactory でコネクターにする)
        Services.AddSingleton<IDbAccessorFactory, DbAccessorFactory>();

        //Extras のフィールド (Example/Design のユーザーモジュールのログイン設定・集計の画面のクロス集計)
        ExtrasDesignerInitializer.Initialize(BlazorRuntime);

        //楽楽販売: AI 用の仕様ドキュメントの登録と、メタ情報をプロジェクトのファイルから読む設定。base.OnStartup より前に呼ぶ
        HanbaiDesignerInitializer.Initialize(DesignerEnvironment);

        base.OnStartup(e);

        //楽楽販売: メニュー Tools > 楽楽販売のメタ情報を更新 とデザインチェックの案内。base.OnStartup の後に呼ぶ
        HanbaiDesignerInitializer.Setup(DesignerEnvironment);
    }
}
