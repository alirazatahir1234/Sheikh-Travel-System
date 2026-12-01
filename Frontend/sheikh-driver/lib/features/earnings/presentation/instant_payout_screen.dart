import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';

/// Instant Payout screen — matches Stitch Teal Velocity design.
/// Transfer earnings to bank account via IPP network.
class InstantPayoutScreen extends ConsumerStatefulWidget {
  const InstantPayoutScreen({super.key});

  @override
  ConsumerState<InstantPayoutScreen> createState() =>
      _InstantPayoutScreenState();
}

class _InstantPayoutScreenState extends ConsumerState<InstantPayoutScreen> {
  static final _fmt = NumberFormat('#,##0.00');
  final _amountCtrl = TextEditingController();
  int _selectedBankIndex = 0;
  bool _loading = false;

  // Placeholder data — replace with real API data
  final _availableBalance = 34205.0; // PKR
  final _dailyCap = 50000.0;
  final _quickAmounts = [500, 1000, 2500, 5000];
  final _banks = [
    _BankAccount(
      name: 'Meezan Bank',
      iban: 'PK36 MEZN 0001 2345 6789 0123',
      accountHolder: 'Ali Raza Tahir',
      type: 'Primary Payout',
      icon: Icons.account_balance,
      verified: true,
    ),
    _BankAccount(
      name: 'JazzCash',
      iban: '0302 •••• 1234',
      accountHolder: 'Ali Raza Tahir',
      type: 'Mobile Wallet',
      icon: Icons.phone_android,
      verified: true,
    ),
  ];

  double get _amount => double.tryParse(
        _amountCtrl.text.replaceAll(',', ''),
      ) ??
      0;

  @override
  void dispose() {
    _amountCtrl.dispose();
    super.dispose();
  }

  void _setQuickAmount(int amount) {
    _amountCtrl.text = _fmt.format(amount);
    setState(() {});
  }

  Future<void> _confirmPayout() async {
    if (_amount <= 0 || _amount > _availableBalance) return;
    final bank = _banks[_selectedBankIndex];

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Confirm Payout'),
        content: Text(
          'Transfer PKR ${_fmt.format(_amount)} to ${bank.name}?\n'
          'Account: ${bank.iban}\n\n'
          'Processing fee: PKR 0.00 (Free)',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('Confirm'),
          ),
        ],
      ),
    );

    if (confirmed != true || !mounted) return;

    setState(() => _loading = true);
    try {
      // TODO: Call payout API
      await Future<void>.delayed(const Duration(seconds: 2));
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('PKR ${_fmt.format(_amount)} transferred to ${bank.name}'),
          backgroundColor: AppColors.success,
        ),
      );
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Payout failed: $e'),
          backgroundColor: AppColors.error,
        ),
      );
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final p = context.sg;

    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(
        title: const Text('Instant Payout'),
      ),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          // Network status badge
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            decoration: BoxDecoration(
              color: AppColors.primary.withValues(alpha: 0.08),
              borderRadius: BorderRadius.circular(AppRadii.sm),
              border: Border.all(
                color: AppColors.primary.withValues(alpha: 0.2),
              ),
            ),
            child: Row(
              children: [
                Container(
                  width: 8,
                  height: 8,
                  decoration: const BoxDecoration(
                    color: AppColors.success,
                    shape: BoxShape.circle,
                  ),
                ),
                const SizedBox(width: 8),
                Text(
                  'SBP RAAST NETWORK',
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w700,
                    letterSpacing: 0.5,
                    color: AppColors.primary,
                  ),
                ),
                const Spacer(),
                Text(
                  '24/7 LIVE',
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w600,
                    color: AppColors.success,
                  ),
                ),
                const SizedBox(width: 6),
                Text(
                  '< 30s',
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w600,
                    color: p.textSecondary,
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 16),

          // Header card
          SgCard(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Instant Wallet Payout',
                  style: TextStyle(
                    fontSize: 18,
                    fontWeight: FontWeight.w800,
                    color: p.textPrimary,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  'Direct settlement to your registered bank account with instant ledger clearance.',
                  style: TextStyle(
                    fontSize: 13,
                    color: p.textSecondary,
                    height: 1.4,
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 12),

          // Available balance
          SgCard(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text(
                      'Available for Instant Withdrawal',
                      style: TextStyle(
                        fontSize: 12,
                        fontWeight: FontWeight.w600,
                        color: p.textSecondary,
                      ),
                    ),
                    Text(
                      'Daily Cap: PKR ${_fmt.format(_dailyCap)}',
                      style: TextStyle(
                        fontSize: 11,
                        color: p.textMuted,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Text(
                  'PKR ${_fmt.format(_availableBalance)}',
                  style: TextStyle(
                    fontSize: 28,
                    fontWeight: FontWeight.w800,
                    color: p.textPrimary,
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 12),

          // Transfer amount
          SgCard(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text(
                      'Transfer Amount',
                      style: TextStyle(
                        fontSize: 14,
                        fontWeight: FontWeight.w700,
                        color: p.textPrimary,
                      ),
                    ),
                    GestureDetector(
                      onTap: () => _setQuickAmount(_availableBalance.round()),
                      child: Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 10,
                          vertical: 4,
                        ),
                        decoration: BoxDecoration(
                          color: AppColors.primaryLight.withValues(alpha: 0.15),
                          borderRadius: BorderRadius.circular(AppRadii.pill),
                        ),
                        child: Text(
                          'MAX',
                          style: TextStyle(
                            fontSize: 11,
                            fontWeight: FontWeight.w700,
                            color: AppColors.primary,
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                TextField(
                  controller: _amountCtrl,
                  keyboardType: TextInputType.number,
                  style: TextStyle(
                    fontSize: 24,
                    fontWeight: FontWeight.w800,
                    color: p.textPrimary,
                  ),
                  decoration: InputDecoration(
                    prefixText: 'PKR  ',
                    prefixStyle: TextStyle(
                      fontSize: 16,
                      fontWeight: FontWeight.w600,
                      color: p.textSecondary,
                    ),
                    hintText: '0.00',
                    border: OutlineInputBorder(
                      borderRadius: BorderRadius.circular(AppRadii.md),
                    ),
                  ),
                  onChanged: (_) => setState(() {}),
                ),
                const SizedBox(height: 10),

                // Quick amounts
                Row(
                  children: _quickAmounts.map((amt) {
                    return Expanded(
                      child: Padding(
                        padding: EdgeInsets.only(
                          right: amt != _quickAmounts.last ? 6 : 0,
                        ),
                        child: OutlinedButton(
                          onPressed: () => _setQuickAmount(amt),
                          style: OutlinedButton.styleFrom(
                            padding: const EdgeInsets.symmetric(vertical: 8),
                            minimumSize: Size.zero,
                            textStyle: const TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                          child: Text('PKR ${NumberFormat('#,##0').format(amt)}'),
                        ),
                      ),
                    );
                  }).toList(),
                ),
              ],
            ),
          ),

          const SizedBox(height: 12),

          // Bank accounts
          SgCard(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text(
                      'Transfer To',
                      style: TextStyle(
                        fontSize: 14,
                        fontWeight: FontWeight.w700,
                        color: p.textPrimary,
                      ),
                    ),
                    TextButton(
                      onPressed: () {},
                      child: const Text(
                        'Manage Banks',
                        style: TextStyle(fontSize: 12),
                      ),
                    ),
                  ],
                ),
                ..._banks.asMap().entries.map((entry) {
                  final i = entry.key;
                  final bank = entry.value;
                  final selected = i == _selectedBankIndex;
                  return GestureDetector(
                    onTap: () => setState(() => _selectedBankIndex = i),
                    child: Container(
                      margin: const EdgeInsets.only(bottom: 8),
                      padding: const EdgeInsets.all(12),
                      decoration: BoxDecoration(
                        color: selected
                            ? AppColors.primary.withValues(alpha: 0.06)
                            : Colors.transparent,
                        borderRadius: BorderRadius.circular(AppRadii.md),
                        border: Border.all(
                          color: selected
                              ? AppColors.primary
                              : p.border,
                          width: selected ? 1.5 : 1,
                        ),
                      ),
                      child: Row(
                        children: [
                          Icon(
                            bank.icon,
                            color: selected
                                ? AppColors.primary
                                : p.textSecondary,
                          ),
                          const SizedBox(width: 12),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  children: [
                                    Text(
                                      bank.name,
                                      style: TextStyle(
                                        fontWeight: FontWeight.w700,
                                        fontSize: 14,
                                        color: p.textPrimary,
                                      ),
                                    ),
                                    if (bank.verified) ...[
                                      const SizedBox(width: 6),
                                      Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 6,
                                          vertical: 1,
                                        ),
                                        decoration: BoxDecoration(
                                          color: AppColors.success
                                              .withValues(alpha: 0.12),
                                          borderRadius: BorderRadius.circular(
                                              AppRadii.pill),
                                        ),
                                        child: Text(
                                          bank.type,
                                          style: TextStyle(
                                            fontSize: 10,
                                            fontWeight: FontWeight.w600,
                                            color: AppColors.success,
                                          ),
                                        ),
                                      ),
                                    ],
                                  ],
                                ),
                                const SizedBox(height: 2),
                                Text(
                                  bank.iban,
                                  style: TextStyle(
                                    fontSize: 12,
                                    color: p.textSecondary,
                                    fontFamily: 'monospace',
                                  ),
                                ),
                              ],
                            ),
                          ),
                          if (selected)
                            Icon(
                              Icons.check_circle,
                              color: AppColors.primary,
                              size: 22,
                            ),
                        ],
                      ),
                    ),
                  );
                }),
              ],
            ),
          ),

          const SizedBox(height: 12),

          // Payout ledger summary
          SgCard(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Payout Ledger Summary',
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                    color: p.textPrimary,
                  ),
                ),
                const SizedBox(height: 10),
                _LedgerRow('Requested Withdrawal', 'PKR ${_fmt.format(_amount)}'),
                _LedgerRow('Processing Fee', 'PKR 0.00'),
                _LedgerRow('SheikhGo Transit Subsidy', '-PKR 0.00'),
                const Divider(height: 16),
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text(
                      'Net Credited Amount',
                      style: TextStyle(
                        fontSize: 14,
                        fontWeight: FontWeight.w700,
                        color: p.textPrimary,
                      ),
                    ),
                    Text(
                      'PKR ${_fmt.format(_amount)}',
                      style: TextStyle(
                        fontSize: 18,
                        fontWeight: FontWeight.w800,
                        color: AppColors.primary,
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),

          const SizedBox(height: 20),

          // Payout button
          SizedBox(
            width: double.infinity,
            height: 52,
            child: FilledButton.icon(
              onPressed: _amount > 0 && !_loading ? _confirmPayout : null,
              icon: _loading
                  ? const SizedBox(
                      width: 20,
                      height: 20,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        valueColor: AlwaysStoppedAnimation(Colors.white),
                      ),
                    )
                  : const Icon(Icons.send_rounded),
              label: Text(
                _loading ? 'Processing...' : 'Authorize Instant Payout',
                style: const TextStyle(
                  fontSize: 16,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ),
          ),

          const SizedBox(height: 12),

          // Security note
          Container(
            padding: const EdgeInsets.all(10),
            decoration: BoxDecoration(
              color: AppColors.chipBg,
              borderRadius: BorderRadius.circular(AppRadii.sm),
            ),
            child: Row(
              children: [
                Icon(Icons.shield_outlined, size: 16, color: AppColors.primary),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    'Guaranteed by SheikhGo Fleet Escrow under Commercial Transport Directive',
                    style: TextStyle(
                      fontSize: 11,
                      color: p.textSecondary,
                    ),
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 24),
        ],
      ),
    );
  }
}

class _LedgerRow extends StatelessWidget {
  const _LedgerRow(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 3),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Text(
            label,
            style: TextStyle(
              fontSize: 13,
              color: context.sg.textSecondary,
            ),
          ),
          Text(
            value,
            style: TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w600,
              color: context.sg.textPrimary,
            ),
          ),
        ],
      ),
    );
  }
}

class _BankAccount {
  const _BankAccount({
    required this.name,
    required this.iban,
    required this.accountHolder,
    required this.type,
    required this.icon,
    required this.verified,
  });

  final String name;
  final String iban;
  final String accountHolder;
  final String type;
  final IconData icon;
  final bool verified;
}
