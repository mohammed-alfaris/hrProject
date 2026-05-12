/// Minimal in-code i18n. Keeps everything in one file so we don't need ARB tooling.
/// Strings are direct ports of what the design prototype uses.
class L {
  final String code;  // 'ar' | 'en'
  const L(this.code);

  bool get isAr => code == 'ar';

  String get of => isAr ? 'من' : 'of';

  // App
  String get appName => 'PulseHR';

  // Auth
  String get loginTitle => isAr ? 'تسجيل الدخول' : 'Sign in';
  String get loginSubtitle => isAr ? 'أدخل بياناتك للدخول إلى حسابك' : 'Enter your credentials to access your account';
  String get username => isAr ? 'اسم المستخدم' : 'Username';
  String get password => isAr ? 'كلمة المرور' : 'Password';
  String get loginCta => isAr ? 'دخول' : 'Sign in';
  String get loginError => isAr ? 'اسم المستخدم أو كلمة المرور غير صحيحة' : 'Invalid username or password';

  // Nav
  String get navHome => isAr ? 'الرئيسية' : 'Home';
  String get navAttendance => isAr ? 'الحضور' : 'Attendance';
  String get navLeaves => isAr ? 'الإجازات' : 'Leaves';
  String get navPayslip => isAr ? 'الرواتب' : 'Payslip';
  String get navProfile => isAr ? 'الملف الشخصي' : 'Profile';

  // Home
  String greeting(String name) => isAr ? 'مرحباً، $name' : 'Hi, $name';
  String get tapToCheckIn => isAr ? 'اضغط لتسجيل الحضور' : 'Tap to check in';
  String get tapToCheckOut => isAr ? 'اضغط لتسجيل الانصراف' : 'Tap to check out';
  String checkedInAt(String time) => isAr ? 'تم تسجيل الحضور $time' : 'Checked in at $time';
  String get annualLeaveAutoCancelled => isAr
      ? 'تم إلغاء إجازتك السنوية لهذا اليوم. أنشئ طلباً جديداً إذا احتجت.'
      : 'Your annual leave for today was cancelled. File a new request if needed.';

  /// Phase 17 — describes exactly what happened to the annual leave after
  /// check-in: full cancel vs shrink-to-past, with date range and refund.
  /// Always ends with "file a new request if needed" so the user knows what
  /// to do next.
  String annualLeaveAutoCancelledDetail({
    required String kind,            // "cancelled" | "shrunk"
    required String startDate,       // "yyyy-MM-dd"
    required String endDate,         // "yyyy-MM-dd"
    required double refundedHours,
  }) {
    final hours = refundedHours == refundedHours.truncateToDouble()
        ? refundedHours.toInt().toString()
        : refundedHours.toStringAsFixed(1);
    final sameDay = startDate == endDate;

    if (kind == 'shrunk') {
      // Past portion stays as taken leave; we trimmed off today + future.
      return isAr
          ? 'تم تقليص إجازتك السنوية لتنتهي أمس وإعادة $hours ساعة إلى رصيدك. أنشئ طلباً جديداً إذا احتجت.'
          : 'Your annual leave was trimmed to end yesterday. $hours hours returned to your balance. File a new request if needed.';
    }

    // kind == "cancelled" — entire leave was today or all future.
    if (sameDay) {
      return isAr
          ? 'تم إلغاء إجازتك السنوية لهذا اليوم وإعادة $hours ساعة إلى رصيدك. أنشئ طلباً جديداً إذا احتجت.'
          : 'Your annual leave for today was cancelled. $hours hours returned to your balance. File a new request if needed.';
    }
    return isAr
        ? 'تم إلغاء إجازتك السنوية من $startDate إلى $endDate وإعادة $hours ساعة إلى رصيدك. أنشئ طلباً جديداً إذا احتجت.'
        : 'Your annual leave ($startDate → $endDate) was cancelled. $hours hours returned to your balance. File a new request if needed.';
  }
  String checkedOutAt(String time) => isAr ? 'تم تسجيل الانصراف $time' : 'Checked out at $time';
  String get alreadyCheckedOut => isAr ? 'تم تسجيل الانصراف لهذا اليوم' : 'Already checked out for today';
  String get geofenceWithin => isAr ? 'داخل النطاق' : 'Within area';
  String get geofenceOutside => isAr ? 'خارج النطاق' : 'Outside area';
  String get geofenceMock => isAr ? 'تم اكتشاف GPS وهمي' : 'Mock GPS detected';
  String get permissionNeeded => isAr ? 'يرجى تفعيل خدمة الموقع' : 'Location permission needed';
  String get scanQr => isAr ? 'مسح رمز QR' : 'Scan QR';
  String get grantPermission => isAr ? 'تفعيل' : 'Enable';
  String get todaysStatus => isAr ? 'حالة اليوم' : "Today's status";
  String get monthlyMissing => isAr ? 'دقائق التأخير الشهرية' : 'Monthly late minutes';
  String get balancePreview => isAr ? 'الأرصدة' : 'Balances';

  // Attendance
  String get daily => isAr ? 'يومي' : 'Daily';
  String get monthly => isAr ? 'شهري' : 'Monthly';
  String get attDate => isAr ? 'التاريخ' : 'Date';
  String get attCheckIn => isAr ? 'الحضور' : 'Check In';
  String get attCheckOut => isAr ? 'الانصراف' : 'Check Out';
  String get attMissing => isAr ? 'الناقص' : 'Missing';
  String get attGap => isAr ? 'فجوة' : 'Gap';
  String get attStatus => isAr ? 'الحالة' : 'Status';
  String get noRecords => isAr ? 'لا توجد سجلات' : 'No records';
  String minutes(int n) => isAr ? '$n دقيقة' : '$n min';
  String days(num n) => isAr ? '${_fmt(n)} يوم' : '${_fmt(n)} days';

  // Leaves
  String get leavesTitle => isAr ? 'الإجازات' : 'Leaves';
  String get annualLeave => isAr ? 'إجازة سنوية' : 'Annual leave';
  String get sickLeave => isAr ? 'إجازة مرضية' : 'Sick leave';
  String get entitled => isAr ? 'المستحق' : 'Entitled';
  String get used => isAr ? 'المستخدم' : 'Used';
  String get remaining => isAr ? 'المتبقي' : 'Remaining';
  String get requestLeave => isAr ? 'طلب إجازة' : 'Request leave';
  String get leaveType => isAr ? 'نوع الإجازة' : 'Leave type';
  String get startDate => isAr ? 'من تاريخ' : 'Start date';
  String get endDate => isAr ? 'إلى تاريخ' : 'End date';
  String get reason => isAr ? 'السبب' : 'Reason';
  String get optional => isAr ? '(اختياري)' : '(optional)';
  String get submit => isAr ? 'إرسال الطلب' : 'Submit';
  String get pending => isAr ? 'قيد المراجعة' : 'Pending';
  String get approved => isAr ? 'مقبولة' : 'Approved';
  String get rejected => isAr ? 'مرفوضة' : 'Rejected';

  // Early-leave (مغادرة)
  String get earlyLeaveTabLeaves => isAr ? 'إجازات' : 'Leaves';
  String get earlyLeaveTabEarly => isAr ? 'مغادرات' : 'Early leaves';
  String get earlyLeaveMine => isAr ? 'طلباتي' : 'My requests';
  String get earlyLeaveAwaiting => isAr ? 'بانتظار موافقتي' : 'Awaiting my approval';
  String get earlyLeaveSubmit => isAr ? 'طلب مغادرة' : 'Request early leave';
  String get earlyLeaveSubmitTitle => isAr ? 'طلب مغادرة جديد' : 'New early-leave request';
  String get earlyLeaveDate => isAr ? 'التاريخ' : 'Date';
  String get earlyLeaveStartTime => isAr ? 'من' : 'From';
  String get earlyLeaveEndTime => isAr ? 'إلى' : 'To';
  String get earlyLeaveDuration => isAr ? 'المدة' : 'Duration';
  String get earlyLeaveReason => isAr ? 'السبب' : 'Reason';
  String get earlyLeaveNoRequests => isAr ? 'لا توجد طلبات مغادرة' : 'No early-leave requests yet';
  String get earlyLeaveApprove => isAr ? 'موافقة' : 'Approve';
  String get earlyLeaveReject => isAr ? 'رفض' : 'Reject';
  String get earlyLeaveRejectNote => isAr ? 'سبب الرفض' : 'Reason for rejection';
  String get earlyLeaveRejectNoteHint => isAr ? '(اختياري)' : '(optional)';
  String earlyLeaveMinutesCap(int max) => isAr
      ? 'الحد الأقصى $max دقيقة لكل طلب'
      : 'Maximum $max minutes per request';
  String get earlyLeaveStatusPendingManager => isAr ? 'بانتظار المدير' : 'Pending manager';
  String get earlyLeaveStatusPendingHr => isAr ? 'بانتظار الموارد البشرية' : 'Pending HR';
  String get earlyLeaveStatusApproved => isAr ? 'موافق عليها' : 'Approved';
  String get earlyLeaveStatusRejected => isAr ? 'مرفوضة' : 'Rejected';
  String get earlyLeaveStatusCancelled => isAr ? 'ملغاة' : 'Cancelled';
  String get earlyLeaveDeductsAnnual => isAr
      ? 'تُخصم الدقائق من رصيد الإجازة السنوية بعد الموافقة'
      : 'Approved minutes will be deducted from annual leave';

  // Payslip
  String get payslipTitle => isAr ? 'الرواتب' : 'Payslip';
  String get gross => isAr ? 'الإجمالي' : 'Gross';
  String get sscEmployee => isAr ? 'الضمان (7.5%)' : 'SSC (7.5%)';
  String get incomeTax => isAr ? 'ضريبة الدخل' : 'Income tax';
  String get otherDeductions => isAr ? 'خصومات أخرى' : 'Other deductions';
  String get net => isAr ? 'الصافي' : 'Net';
  String get jod => isAr ? 'د.أ' : 'JOD';
  String get noPayslips => isAr ? 'لا توجد قسائم راتب' : 'No payslips yet';

  // Profile
  String get profileTitle => isAr ? 'الملف الشخصي' : 'Profile';
  String get employeeCode => isAr ? 'رقم الموظف' : 'Employee code';
  String get nationalId => isAr ? 'الرقم الوطني' : 'National ID';
  String get hireDate => isAr ? 'تاريخ التعيين' : 'Hire date';
  String get department => isAr ? 'القسم' : 'Department';
  String get jobTitle => isAr ? 'المسمى الوظيفي' : 'Job title';
  String get branch => isAr ? 'الفرع' : 'Branch';
  String get language => isAr ? 'اللغة' : 'Language';
  String get logout => isAr ? 'تسجيل الخروج' : 'Logout';

  // Admin / HR-only mode (when signed-in user has no employee profile)
  String get adminGreeting => isAr ? 'لوحة الموارد البشرية' : 'HR dashboard';
  String get adminSubtitle => isAr
      ? 'حسابك حساب إداري — راجع طلبات المغادرة بانتظار الموارد البشرية أدناه.'
      : 'Your account is admin-only — review early-leave requests awaiting HR below.';
  String adminPendingCount(int n) => isAr
      ? '$n طلب مغادرة بانتظار موافقتك'
      : '$n early-leave request${n == 1 ? '' : 's'} awaiting your approval';
  String get adminGoToInbox => isAr ? 'فتح صندوق المراجعة' : 'Open review inbox';
  String get adminUnavailable => isAr
      ? 'هذه الصفحة متاحة لحسابات الموظفين فقط'
      : 'This page is only available for employee accounts';

  // Pills
  String get pillPresent => isAr ? 'ملتزم' : 'Compliant';
  String get pillWithinGrace => isAr ? 'ملتزم ضمن فترة السماح' : 'Within grace';
  String get pillLate => isAr ? 'متأخر' : 'Late';
  String get pillExceeded => isAr ? 'متجاوز' : 'Exceeded';
  String get pillLateAndExceeded => isAr ? 'متأخر ومتجاوز' : 'Late & Exceeded';
  String get pillOnLeave => isAr ? 'في إجازة' : 'On leave';
  String get pillAbsent => isAr ? 'غائب' : 'Absent';
  String get pillDailyLate => isAr ? 'متأخر' : 'Late';

  String _fmt(num n) {
    final s = n.toStringAsFixed(2);
    return s.endsWith('.00') ? s.substring(0, s.length - 3) : s;
  }
}
