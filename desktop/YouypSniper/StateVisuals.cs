using Avalonia.Media;
using YouypSniper.Domain;

namespace YouypSniper;

/// <summary>任务状态配色：卡片胶囊、左侧色条、详情页都取这里，保证一致。</summary>
public static class StateVisuals
{
    public static IBrush BrushOf(string state) => state switch
    {
        TaskStates.Running => Brush.Parse("#4CC2FF"),
        TaskStates.Done => Brush.Parse("#7CD992"),
        TaskStates.Failed => Brush.Parse("#E57373"),
        TaskStates.Stopped => Brush.Parse("#E0A458"),
        _ => Brush.Parse("#9E9E9E"),
    };
}