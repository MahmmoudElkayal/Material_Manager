using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class AuditLogViewModel : ObservableObject
    {
        private readonly IAuditReader _auditReader;

        private string _entryCountText = "0 entry(ies)";
        private bool _isIntegrityValid = true;
        private string _integrityBannerText = string.Empty;

        public AuditLogViewModel(IAuditReader auditReader)
        {
            _auditReader = auditReader ?? throw new ArgumentNullException(nameof(auditReader));
            Entries = new ObservableCollection<AuditEntry>();
            RefreshCommand = new RelayCommand(Refresh);

            Refresh();
        }

        public ObservableCollection<AuditEntry> Entries { get; }
        public RelayCommand RefreshCommand { get; }

        public string EntryCountText
        {
            get => _entryCountText;
            private set => SetProperty(ref _entryCountText, value);
        }

        public bool IsIntegrityValid
        {
            get => _isIntegrityValid;
            private set => SetProperty(ref _isIntegrityValid, value);
        }

        public string IntegrityBannerText
        {
            get => _integrityBannerText;
            private set => SetProperty(ref _integrityBannerText, value);
        }

        public void Refresh()
        {
            IReadOnlyList<AuditEntry> entries = _auditReader.GetEntries();
            Entries.Clear();
            foreach (AuditEntry entry in entries.Reverse())
            {
                Entries.Add(entry);
            }

            EntryCountText = $"{entries.Count} entry(ies)";

            AuditVerificationResult verification = _auditReader.VerifyIntegrity();
            IsIntegrityValid = verification.IsValid;
            IntegrityBannerText = verification.IsValid
                ? $"INTEGRITY VERIFIED — {verification.EntryCount} entry(ies) — {verification.Message}"
                : $"TAMPER DETECTED — {verification.Message}";
        }
    }
}
