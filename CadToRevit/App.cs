using System;
using System.Reflection;
using Autodesk.Revit.UI;

namespace CadToRevit
{
    public class App : IExternalApplication
    {
        private const string TabName = "CadToRevit";
        private const string PanelName = "Tools";

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                try
                {
                    application.CreateRibbonTab(TabName);
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException)
                {
                    // Tab already exists in this session.
                }

                RibbonPanel panel = application.CreateRibbonPanel(TabName, PanelName);
                string assemblyPath = Assembly.GetExecutingAssembly().Location;

                AddButton(panel, "CadToRevit_HelloWorld", "\u6d4b\u8bd5\u5f39\u7a97", assemblyPath, "CadToRevit.Commands.HelloWorldCommand", "\u8fd0\u884c\u6700\u5c0f\u63d2\u4ef6\u8fde\u901a\u6027\u6d4b\u8bd5\u3002");
                AddButton(panel, "CadToRevit_AnalyzeCadLink", "\u5206\u6790CAD\u56fe\u5c42", assemblyPath, "CadToRevit.Commands.AnalyzeCadLinkCommand", "\u8bfb\u53d6 CAD Link \u5e76\u6309\u56fe\u5c42\u7edf\u8ba1\u66f2\u7ebf\u6570\u91cf\u3002");
                AddButton(panel, "CadToRevit_AnalyzeLayers", "\u56fe\u5c42\u8bed\u4e49\u5206\u6790", assemblyPath, "CadToRevit.Commands.AnalyzeLayersCommand", "\u7edf\u8ba1\u56fe\u5c42\u51e0\u4f55\u5e76\u8f93\u51fa\u8bed\u4e49\u6620\u5c04\u63a8\u65ad\u3002");
                AddButton(panel, "CadToRevit_ShowConfigDebug", "Show Config Debug", assemblyPath, "CadToRevit.Commands.ShowConfigDebugCommand", "\u67e5\u770b WallRecognitionConfig \u8bfb\u53d6\u8def\u5f84\u4e0e\u5f53\u524d\u53c2\u6570\u3002");
                AddButton(panel, "CadToRevit_WallWizard", "\u5899\u8bc6\u522b\u5411\u5bfc", assemblyPath, "CadToRevit.Commands.WallWizardCommand", "MVP-1: unit + wall candidate scoring + preview + create.");
                AddButton(panel, "CadToRevit_AnalyzeCadSegments", "\u5206\u6790CAD\u7ebf\u6bb5", assemblyPath, "CadToRevit.Commands.AnalyzeCadSegmentsCommand", "\u6807\u51c6\u5316 WALL/DOOR/GRID \u7ebf\u6bb5\u5e76\u8f93\u51fa\u8bca\u65ad\u3002");
                AddButton(panel, "CadToRevit_AnalyzeWallCenterlines", "\u5206\u6790\u5899\u4e2d\u7ebf", assemblyPath, "CadToRevit.Commands.AnalyzeWallCenterlinesCommand", "\u4ece WALL \u53cc\u7ebf\u8bc6\u522b\u5899\u4e2d\u7ebf\u3002");
                AddButton(panel, "CadToRevit_CreateWallsFromCenterlines", "\u521b\u5efa\u5899\u4f53", assemblyPath, "CadToRevit.Commands.CreateWallsFromCenterlinesCommand", "\u6309\u9ed8\u8ba4\u53c2\u6570\u4ece\u5899\u4e2d\u7ebf\u521b\u5efa Revit \u5899\u4f53\u3002");
                AddButton(panel, "CadToRevit_AnalyzeDoorCandidates", "\u5206\u6790\u95e8\u5019\u9009", assemblyPath, "CadToRevit.Commands.AnalyzeDoorCandidatesCommand", "\u8bc6\u522b\u95e8\u5019\u9009\u5e76\u5339\u914d\u5bbf\u4e3b\u5899\uff0c\u8be6\u7ec6\u7ed3\u679c\u5199\u65e5\u5fd7\u3002");
                AddButton(panel, "CadToRevit_CreateDoors", "\u521b\u5efa\u95e8", assemblyPath, "CadToRevit.Commands.CreateDoorsCommand", "\u9a8c\u8bc1\u7248\uff1a\u6309\u6700\u8fd1\u5899\u5f3a\u5236\u521b\u5efa\u95e8\u65cf\u3002");
                AddButton(panel, "CadToRevit_CreateWindows", "\u521b\u5efa\u7a97\u6237", assemblyPath, "CadToRevit.Commands.CreateWindowsCommand", "\u9a8c\u8bc1\u7248\uff1a\u6309\u6700\u8fd1\u5899\u521b\u5efa\u7a97\u65cf\u5e76\u8f93\u51fa\u65e5\u5fd7\u3002");

                return Result.Succeeded;
            }
            catch
            {
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        private static void AddButton(
            RibbonPanel panel,
            string buttonId,
            string buttonText,
            string assemblyPath,
            string commandClass,
            string tooltip)
        {
            PushButtonData buttonData = new PushButtonData(
                buttonId,
                buttonText,
                assemblyPath,
                commandClass);

            PushButton button = panel.AddItem(buttonData) as PushButton;
            if (button != null)
            {
                button.ToolTip = tooltip;
            }
        }
    }
}
