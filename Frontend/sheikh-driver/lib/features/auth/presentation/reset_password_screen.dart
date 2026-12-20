import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/auth_api.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';

/// Completes driver password reset with the one-time code from SMS (or DevMode).
/// When [ticket] is set (from a forced password change), the code field is hidden
/// and the screen calls setStaffPassword instead of resetPassword.
class ResetPasswordScreen extends ConsumerStatefulWidget {
  const ResetPasswordScreen({super.key, this.initialToken, this.ticket});

  final String? initialToken;
  final String? ticket;

  @override
  ConsumerState<ResetPasswordScreen> createState() =>
      _ResetPasswordScreenState();
}

class _ResetPasswordScreenState extends ConsumerState<ResetPasswordScreen> {
  late final TextEditingController _token;
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  final _formKey = GlobalKey<FormState>();
  bool _busy = false;
  String? _error;
  bool get _isTicketMode => widget.ticket != null && widget.ticket!.isNotEmpty;

  @override
  void initState() {
    super.initState();
    _token = TextEditingController(text: widget.initialToken ?? '');
  }

  @override
  void dispose() {
    _token.dispose();
    _password.dispose();
    _confirm.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      if (_isTicketMode) {
        await ref.read(authApiProvider).setStaffPassword(
              ticket: widget.ticket!,
              newPassword: _password.text,
            );
      } else {
        await ref.read(authApiProvider).resetPassword(
              token: _token.text,
              newPassword: _password.text,
            );
      }
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
            content: Text(context.l10n.passwordUpdatedSignInWithYour)),
      );
      context.go('/login');
    } catch (e) {
      if (!mounted) return;
      setState(() => _error = ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(title: Text(context.l10n.resetPassword)),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(20, 12, 20, 24),
        children: [
          SgCard(
            padding: const EdgeInsets.fromLTRB(18, 18, 18, 18),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  _isTicketMode
                      ? context.l10n.setNewPasswordToSignIn
                      : context.l10n.chooseNewPassword,
                  style: Theme.of(context).textTheme.titleMedium?.copyWith(
                        color: p.textPrimary,
                        fontWeight: FontWeight.w800,
                        letterSpacing: -0.3,
                      ),
                ),
                const SizedBox(height: 8),
                if (!_isTicketMode)
                  Text(
                    context.l10n.enterResetCodeFromSmsAnd,
                    style: TextStyle(
                      fontSize: 14,
                      color: p.textSecondary,
                      height: 1.4,
                    ),
                  ),
                const SizedBox(height: 20),
                Form(
                  key: _formKey,
                  child: Column(
                    children: [
                      if (!_isTicketMode) ...[
                        SgSheetTextFormField(
                          controller: _token,
                          label: context.l10n.resetCode,
                          validator: (v) => (v == null || v.trim().isEmpty)
                              ? context.l10n.codeIsRequired
                              : null,
                        ),
                        const SizedBox(height: 12),
                      ],
                      SgSheetTextFormField(
                        controller: _password,
                        label: context.l10n.newPassword,
                        obscureText: true,
                        keyboardType: TextInputType.visiblePassword,
                        validator: (v) {
                          if (v == null || v.length < 6) {
                            return context.l10n.atLeast6Characters;
                          }
                          return null;
                        },
                      ),
                      const SizedBox(height: 12),
                      SgSheetTextFormField(
                        controller: _confirm,
                        label: context.l10n.confirmPassword,
                        obscureText: true,
                        keyboardType: TextInputType.visiblePassword,
                        validator: (v) {
                          if (v != _password.text) {
                            return context.l10n.passwordsDoNotMatch;
                          }
                          return null;
                        },
                      ),
                    ],
                  ),
                ),
                if (_error != null) ...[
                  const SizedBox(height: 12),
                  Container(
                    padding: const EdgeInsets.all(12),
                    decoration: BoxDecoration(
                      color: AppColors.error.withValues(alpha: 0.08),
                      borderRadius: BorderRadius.circular(AppRadii.sm),
                      border: Border.all(
                        color: AppColors.error.withValues(alpha: 0.22),
                      ),
                    ),
                    child: Text(
                      _error!,
                      style: const TextStyle(
                        color: AppColors.error,
                        fontSize: 13,
                        fontWeight: FontWeight.w600,
                        height: 1.3,
                      ),
                    ),
                  ),
                ],
                const SizedBox(height: 20),
                SizedBox(
                  height: 48,
                  child: FilledButton(
                    onPressed: _busy ? null : _submit,
                    child: _busy
                        ? const SizedBox(
                            height: 20,
                            width: 20,
                            child: CircularProgressIndicator(
                              strokeWidth: 2,
                              color: Colors.white,
                            ),
                          )
                        : Text(
                            context.l10n.updatePassword,
                            style: const TextStyle(fontWeight: FontWeight.w700),
                          ),
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 8),
          TextButton(
            onPressed: () => context.go('/login'),
            child: Text(
              context.l10n.backToLogin,
              style: TextStyle(
                fontWeight: FontWeight.w700,
                color: p.textSecondary,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
