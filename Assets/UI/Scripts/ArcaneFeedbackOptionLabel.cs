using TMPro;
using UnityEngine;
namespace CardGame.UI
{
    public sealed class ArcaneFeedbackOptionLabel : MonoBehaviour
    {
        private FeedbackOption option;private string title;private TMP_Text label;
        public void Configure(FeedbackOption value,string text){option=value;title=text;label=GetComponentInChildren<TMP_Text>();Refresh();}
        public void Refresh(){bool on=ArcaneFeedbackPreferences.Get(option);label.text=title+"\n"+(on?"AÇIK":"KAPALI");label.color=on?ArcaneUIFactory.Gold:new Color(.68f,.68f,.68f);}
    }
}
