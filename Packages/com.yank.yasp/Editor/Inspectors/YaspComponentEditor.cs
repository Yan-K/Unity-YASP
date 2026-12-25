using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    internal abstract class YaspComponentEditor : YaspEditor
    {
        private protected sealed override Func<List<SetupHint>> FindHints()
        {
            YaspComponent[] components = targets.Cast<YaspComponent>().ToArray();
            return () => SetupCheck.Run(components);
        }

        private protected sealed override IEnumerable<VisualElement> HeadButtons()
        {
            if (!IsInManager) yield return new PreviewButton((YaspComponent)target);
        }
    }
}
