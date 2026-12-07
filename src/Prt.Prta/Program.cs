using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Gui;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 无界面通道：给构建脚本与自检用（图形界面之外也必须能验证编译器）。
        if (args.Length > 0 && args[0] == "--compile")
        {
            return PrtaCli.Compile(args);
        }

        if (args.Length > 0 && args[0] == "--selftest")
        {
            return PrtaCli.SelfTest();
        }

        // 文档级通道：真的解析一份 .prt、真的执行其中的 ::: run 块，并打印端口结果。
        if (args.Length > 0 && args[0] == "--run")
        {
            return PrtaCli.RunDocument(args);
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
