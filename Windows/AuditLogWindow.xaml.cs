using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Read-only audit log viewer with hash-chain integrity verification.
    /// </summary>
    public partial class AuditLogWindow : Window
    {
        private static readonly SolidColorBrush VerifiedBackground = CreateFrozenBrush(0xE8, 0xF5, 0xE9);
        private static readonly SolidColorBrush VerifiedBorder = CreateFrozenBrush(0x81, 0xC7, 0x84);
        private static readonly SolidColorBrush VerifiedTextColor = CreateFrozenBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush TamperedBackground = CreateFrozenBrush(0xFF, 0xEB, 0xEE);
        private static readonly SolidColorBrush TamperedBorder = CreateFrozenBrush(0xE5, 0x73, 0x73);
        private static readonly SolidColorBrush TamperedTextColor = CreateFrozenBrush(0xB7, 0x1C, 0x1C);

        private readonly IAuditReader _auditReader;

        public AuditLogWindow(IAuditReader auditReader)
        {
            ArgumentNullException.ThrowIfNull(auditReader);

            _auditReader = auditReader;
            InitializeComponent();
            LoadAudit();
        }

        private void LoadAudit()
        {
            IReadOnlyList<AuditEntry> entries = _auditReader.GetEntries();
            AuditEntriesGrid.ItemsSource = entries.Reverse().ToList();
            EntryCountText.Text = $"{entries.Count} entry(ies)";

            AuditVerificationResult verification = _auditReader.VerifyIntegrity();

            if (verification.IsValid)
            {
                IntegrityBanner.Background = VerifiedBackground;
                IntegrityBanner.BorderBrush = VerifiedBorder;
                IntegrityText.Foreground = VerifiedTextColor;
                IntegrityText.Text =
                    $"INTEGRITY VERIFIED — {verification.EntryCount} entry(ies) — {verification.Message}";
            }
            else
            {
                IntegrityBanner.Background = TamperedBackground;
                IntegrityBanner.BorderBrush = TamperedBorder;
                IntegrityText.Foreground = TamperedTextColor;
                IntegrityText.Text = $"TAMPER DETECTED — {verification.Message}";
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            LoadAudit();
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
