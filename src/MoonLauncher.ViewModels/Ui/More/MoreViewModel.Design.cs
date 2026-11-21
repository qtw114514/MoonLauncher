using System;
using System.Collections.Generic;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.More
{
    public sealed partial class MoreViewModel
    {
        private IList<MoreFaqItem> _faqItems;

        public RelayCommand ToggleFaqCommand { get; private set; }

        public string Title { get { return L.Ui.NavMore; } }
        public string Subtitle { get { return L.More.Subtitle; } }
        public string AboutName { get { return L.App.Title; } }
        public string AboutMeta { get { return string.Format(L.More.VersionFormat, "v" + VersionText) + " · " + L.More.AboutTagline; } }
        public string AboutSectionTitle { get { return L.More.AboutSectionTitle; } }
        public string AboutIntro { get { return L.More.AboutIntro; } }
        public string AcknowledgementsProjects { get { return L.More.AcknowledgementsProjects; } }
        public string LegalText { get { return string.Format(L.More.LegalFormat, L.App.Title + " v" + VersionText); } }
        public string OfficialSourceNameText { get { return L.More.OfficialSourceName; } }
        public string CheckingText { get { return L.Ui.CommonChecking; } }

        public IList<MoreFaqItem> FaqItems { get { return _faqItems; } }

        private void InitializeDesign()
        {
            _faqItems = new List<MoreFaqItem>
            {
                new MoreFaqItem(() => L.More.FaqDownloadSlowQuestion, () => L.More.FaqDownloadSlowAnswer, true),
                new MoreFaqItem(() => L.More.FaqJavaMismatchQuestion, () => L.More.FaqJavaMismatchAnswer, false),
                new MoreFaqItem(() => L.More.FaqModNotWorkingQuestion, () => L.More.FaqModNotWorkingAnswer, false),
                new MoreFaqItem(() => L.More.FaqCrashQuestion, () => L.More.FaqCrashAnswer, false),
            };
            ToggleFaqCommand = new RelayCommand(ToggleFaq, null);
        }

        private void ToggleFaq(object parameter)
        {
            MoreFaqItem target = parameter as MoreFaqItem;
            bool open = target != null && !target.IsOpen;
            for (int i = 0; i < _faqItems.Count; i++)
            {
                _faqItems[i].IsOpen = open && ReferenceEquals(_faqItems[i], target);
            }
        }

        private void RefreshDesignLabels()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Subtitle");
            RaisePropertyChanged("AboutName");
            RaisePropertyChanged("AboutMeta");
            RaisePropertyChanged("AboutSectionTitle");
            RaisePropertyChanged("AboutIntro");
            RaisePropertyChanged("AcknowledgementsProjects");
            RaisePropertyChanged("LegalText");
            RaisePropertyChanged("OfficialSourceNameText");
            RaisePropertyChanged("CheckingText");
            if (_faqItems != null)
            {
                for (int i = 0; i < _faqItems.Count; i++)
                {
                    _faqItems[i].RefreshLabel();
                }
            }
        }
    }

    public sealed class MoreFaqItem : ViewModelBase
    {
        private readonly Func<string> _question;
        private readonly Func<string> _answer;
        private bool _isOpen;

        internal MoreFaqItem(Func<string> question, Func<string> answer, bool isOpen)
        {
            _question = question;
            _answer = answer;
            _isOpen = isOpen;
        }

        public string Question { get { return _question(); } }

        public string Answer { get { return _answer(); } }

        public bool IsOpen
        {
            get { return _isOpen; }
            set
            {
                if (_isOpen == value)
                {
                    return;
                }

                _isOpen = value;
                RaisePropertyChanged("IsOpen");
            }
        }

        internal void RefreshLabel()
        {
            RaisePropertyChanged("Question");
            RaisePropertyChanged("Answer");
        }
    }
}
