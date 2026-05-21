import React, { useState } from 'react'

// Public legal page. Mounted at /privacy outside the ProtectedRoute so it can
// be linked from App Store / Play Store / mobile login screen without an
// authenticated session. Bilingual (AR/EN) toggle preserved inside the page
// itself so the URL stays the same in both languages — store listings only
// support one canonical privacy URL.
export function PrivacyPolicyPage() {
  const [lang, setLang] = useState<'ar' | 'en'>('ar')
  const isAr = lang === 'ar'

  return (
    <div
      dir={isAr ? 'rtl' : 'ltr'}
      lang={isAr ? 'ar' : 'en'}
      className="min-h-screen bg-white text-gray-900"
    >
      <header className="border-b border-gray-200">
        <div className="max-w-3xl mx-auto px-6 py-4 flex items-center justify-between">
          <a href="https://hr.pulsejo.com" className="font-bold text-blue-700 text-lg">
            PulseHR
          </a>
          <button
            type="button"
            onClick={() => setLang(isAr ? 'en' : 'ar')}
            className="text-sm border border-gray-300 rounded-md px-3 py-1.5 hover:bg-gray-50"
          >
            {isAr ? 'English' : 'العربية'}
          </button>
        </div>
      </header>

      <main className="max-w-3xl mx-auto px-6 py-10 leading-relaxed">
        {isAr ? <ArabicPolicy /> : <EnglishPolicy />}
      </main>

      <footer className="border-t border-gray-200 mt-12">
        <div className="max-w-3xl mx-auto px-6 py-6 text-sm text-gray-500 flex flex-wrap gap-x-4 gap-y-1">
          <span>© {new Date().getFullYear()} PulseHR</span>
          <span>·</span>
          <a href="mailto:dev@pulsejo.com" className="hover:text-gray-700">dev@pulsejo.com</a>
        </div>
      </footer>
    </div>
  )
}

function H1({ children }: { children: React.ReactNode }) {
  return <h1 className="text-3xl font-bold mb-2">{children}</h1>
}
function H2({ children }: { children: React.ReactNode }) {
  return <h2 className="text-xl font-semibold mt-8 mb-3">{children}</h2>
}
function P({ children }: { children: React.ReactNode }) {
  return <p className="mb-3 text-gray-800">{children}</p>
}
function Ul({ children }: { children: React.ReactNode }) {
  return <ul className="list-disc ps-6 mb-3 space-y-1 text-gray-800">{children}</ul>
}

function EnglishPolicy() {
  return (
    <>
      <H1>Privacy Policy</H1>
      <P className="text-sm text-gray-500">Last updated: 21 May 2026</P>

      <H2>1. Who we are</H2>
      <P>
        PulseHR is an HR and payroll software platform operated by Pulse International for
        employer organizations in Jordan. The app is provided to you by your employer to
        manage your employment-related interactions: attendance, leave requests, payslips,
        and personal HR details.
      </P>
      <P>
        Your employer is the <strong>data controller</strong> for personal information
        processed through the platform. Pulse International acts as a <strong>data
        processor</strong> on the employer's behalf, under a written agreement.
      </P>

      <H2>2. What we collect</H2>
      <Ul>
        <li>Identification: full name (Arabic and English), national ID number, gender, date of birth, marital status.</li>
        <li>Contact: phone number, email address, home address.</li>
        <li>Employment: employee code, job title, department, branch, manager, hire date, contract type, salary structure.</li>
        <li>Payroll: monthly salary entries, social security contributions, income tax, bonuses and deductions, bank account details for salary transfer.</li>
        <li>Attendance: check-in and check-out timestamps, late minutes, monthly summaries. When using QR check-in, the device's geographic coordinates at the moment of check-in to verify presence within the assigned branch geofence.</li>
        <li>Leave: leave requests, balances, approvals, supporting reasons.</li>
        <li>Device: Firebase Cloud Messaging push token, device platform (iOS/Android), and device model, to deliver notifications.</li>
        <li>Technical: IP address, browser/app version, and operation timestamps for security logging.</li>
      </Ul>

      <H2>3. Why we collect it</H2>
      <Ul>
        <li>Performance of your employment contract — payroll, attendance, leave administration.</li>
        <li>Compliance with Jordanian Labour Law, Social Security Law, and Income Tax Law.</li>
        <li>Security of the platform — preventing unauthorized access and detecting abuse.</li>
        <li>Operational notifications — leave approvals, payslip availability, important HR announcements.</li>
      </Ul>

      <H2>4. How long we keep it</H2>
      <P>
        Active employment records are retained for the duration of your employment. After
        you leave the organization, records required under Jordanian Labour Law (e.g.
        payroll, attendance, end-of-service calculations) are retained for up to seven (7)
        years. Records not required by law are anonymized or deleted within ninety (90)
        days of your final settlement.
      </P>

      <H2>5. Who can see your data</H2>
      <Ul>
        <li>You — through this app, all your own records.</li>
        <li>Your direct manager — your attendance, leave requests, and basic profile.</li>
        <li>Your employer's HR administrators — full HR records for legitimate HR purposes.</li>
        <li>Pulse International technical staff — only when strictly necessary for support, debugging, or maintenance, subject to confidentiality obligations.</li>
        <li>Government authorities — only where required by law (e.g. Social Security Corporation, Income and Sales Tax Department).</li>
      </Ul>
      <P>We do <strong>not</strong> sell, rent, or share your personal data for marketing or advertising purposes.</P>

      <H2>6. Location data</H2>
      <P>
        The mobile app requests <em>"When In Use"</em> location permission for attendance
        check-in only. Coordinates are captured at the moment you tap "Check In" and are
        used only to verify you are within the geofence of your assigned branch. We do not
        track your location at any other time. The coordinates are not shared with third
        parties and are not used for marketing.
      </P>

      <H2>7. Push notifications</H2>
      <P>
        The app uses Firebase Cloud Messaging (a Google service) to deliver notifications
        about leave approvals, payroll, and HR announcements. The device's FCM token is
        stored on our servers in association with your account so we can address
        notifications to you. You can disable notifications in your device's system
        settings at any time.
      </P>

      <H2>8. Security</H2>
      <P>
        Data in transit is protected with TLS (HTTPS). Authentication tokens are stored in
        the device's Keychain (iOS) or EncryptedSharedPreferences / Keystore (Android).
        Server-side passwords are hashed with bcrypt. Access to the admin web is
        role-based, and every action that modifies HR records is logged.
      </P>

      <H2>9. Your rights</H2>
      <Ul>
        <li>Access — view your records inside the app at any time.</li>
        <li>Correction — request corrections to inaccurate data through your HR contact.</li>
        <li>Withdrawal — uninstall the app to stop further data collection by the device. Note that records held by your employer for legal compliance are retained as described above regardless of app removal.</li>
      </Ul>
      <P>
        Requests related to your data should be sent to your employer's HR department in
        the first instance, or to <a className="text-blue-700 underline" href="mailto:dev@pulsejo.com">dev@pulsejo.com</a> for technical assistance.
      </P>

      <H2>10. Children</H2>
      <P>
        The platform is intended only for adults employed by participating organizations.
        It is not directed at children.
      </P>

      <H2>11. Changes to this policy</H2>
      <P>
        We may update this policy from time to time. Material changes will be communicated
        through the app or by your employer. The "Last updated" date at the top of this
        page indicates when the current version became effective.
      </P>

      <H2>12. Contact</H2>
      <P>
        Pulse International<br />
        Amman, Jordan<br />
        Email: <a className="text-blue-700 underline" href="mailto:dev@pulsejo.com">dev@pulsejo.com</a>
      </P>
    </>
  )
}

function ArabicPolicy() {
  return (
    <>
      <H1>سياسة الخصوصية</H1>
      <P className="text-sm text-gray-500">آخر تحديث: 21 أيار 2026</P>

      <H2>1. من نحن</H2>
      <P>
        PulseHR هي منصة لإدارة الموارد البشرية والرواتب تشغّلها شركة Pulse International لخدمة المؤسسات في الأردن.
        يوفّر صاحب العمل هذا التطبيق للموظفين لإدارة شؤونهم الوظيفية اليومية: الحضور، طلبات الإجازة، قسائم الراتب،
        والمعلومات الشخصية المرتبطة بالعمل.
      </P>
      <P>
        صاحب العمل هو <strong>المسؤول عن البيانات</strong> التي تُعالَج من خلال المنصة. تعمل Pulse International
        بصفة <strong>معالِج للبيانات</strong> بالنيابة عن صاحب العمل بموجب اتفاقية مكتوبة.
      </P>

      <H2>2. البيانات التي نجمعها</H2>
      <Ul>
        <li>التعريف: الاسم الكامل (بالعربية والإنجليزية)، الرقم الوطني، الجنس، تاريخ الميلاد، الحالة الاجتماعية.</li>
        <li>الاتصال: رقم الهاتف، البريد الإلكتروني، عنوان السكن.</li>
        <li>الوظيفة: رقم الموظف، المسمى الوظيفي، القسم، الفرع، المدير المباشر، تاريخ التعيين، نوع العقد، هيكل الراتب.</li>
        <li>الرواتب: قسائم الراتب الشهرية، اشتراكات الضمان الاجتماعي، ضريبة الدخل، المكافآت والحسومات، تفاصيل الحساب البنكي للتحويل.</li>
        <li>الحضور: وقت تسجيل الدخول والخروج، دقائق التأخير، الملخصات الشهرية. عند استخدام تسجيل الحضور عبر QR، تُلتقط إحداثيات الجهاز الجغرافية لحظة التسجيل للتحقق من وجودك ضمن نطاق الفرع المسموح.</li>
        <li>الإجازات: طلبات الإجازة، الأرصدة، الاعتمادات، الأسباب المرفقة.</li>
        <li>الجهاز: رمز الإشعارات (Firebase Cloud Messaging)، نظام التشغيل (iOS/Android)، وطراز الجهاز لإرسال الإشعارات.</li>
        <li>التقني: عنوان IP، إصدار المتصفح/التطبيق، وأوقات العمليات لأغراض السجلات الأمنية.</li>
      </Ul>

      <H2>3. الغرض من جمع البيانات</H2>
      <Ul>
        <li>تنفيذ عقد العمل بينك وبين صاحب العمل — الرواتب، الحضور، إدارة الإجازات.</li>
        <li>الامتثال لقانون العمل الأردني، وقانون الضمان الاجتماعي، وقانون ضريبة الدخل.</li>
        <li>أمن المنصة — منع الوصول غير المصرّح به والكشف عن الاستخدام المشبوه.</li>
        <li>الإشعارات التشغيلية — اعتماد الإجازات، توفر قسائم الراتب، الإعلانات المهمة.</li>
      </Ul>

      <H2>4. مدة الاحتفاظ بالبيانات</H2>
      <P>
        تُحفَظ سجلات الموظفين النشطين طوال فترة العمل. وبعد انتهاء الخدمة، تُحفَظ السجلات التي يفرض القانون
        الاحتفاظ بها (مثل الرواتب، الحضور، حسابات نهاية الخدمة) لمدة تصل إلى سبع (7) سنوات. أما البيانات التي
        لا يستوجبها القانون فيتم إخفاؤها أو حذفها خلال تسعين (90) يوماً من تسوية مستحقاتك النهائية.
      </P>

      <H2>5. من يمكنه الاطلاع على بياناتك</H2>
      <Ul>
        <li>أنت — عبر التطبيق، تستطيع الاطلاع على جميع سجلاتك الخاصة.</li>
        <li>مديرك المباشر — يطّلع على حضورك، طلبات إجازتك، وبياناتك الأساسية.</li>
        <li>مديرو الموارد البشرية لدى صاحب العمل — للأغراض الإدارية المشروعة.</li>
        <li>الفريق التقني في Pulse International — فقط عند الضرورة لأغراض الدعم أو الصيانة، وبموجب التزامات السرية.</li>
        <li>الجهات الحكومية — فقط عند الإلزام القانوني (مثل المؤسسة العامة للضمان الاجتماعي ودائرة ضريبة الدخل والمبيعات).</li>
      </Ul>
      <P>نحن <strong>لا نبيع</strong> بياناتك ولا نؤجّرها ولا نشاركها لأغراض تسويقية أو إعلانية.</P>

      <H2>6. بيانات الموقع الجغرافي</H2>
      <P>
        يطلب التطبيق صلاحية الموقع <em>«أثناء الاستخدام فقط»</em> لأغراض تسجيل الحضور حصراً. تُلتقط الإحداثيات
        لحظة الضغط على زر «تسجيل الحضور» للتحقق من وجودك ضمن نطاق فرعك المخصص، ولا يجري تتبع موقعك في أي وقت
        آخر. لا تُشارَك هذه البيانات مع أي طرف ثالث ولا تُستخدم لأغراض تسويقية.
      </P>

      <H2>7. الإشعارات</H2>
      <P>
        يستخدم التطبيق خدمة Firebase Cloud Messaging (من Google) لإيصال الإشعارات الخاصة باعتمادات الإجازات،
        الرواتب، وإعلانات الموارد البشرية. يُحفَظ رمز إشعار الجهاز لدينا مرتبطاً بحسابك بحيث نستطيع توجيه
        الإشعارات إليك. يمكنك تعطيل الإشعارات من إعدادات نظام جهازك في أي وقت.
      </P>

      <H2>8. الأمن</H2>
      <P>
        تُحمى البيانات أثناء النقل عبر بروتوكول TLS (HTTPS). تُخزَّن رموز الجلسات داخل Keychain على iOS وعبر
        EncryptedSharedPreferences على Android. تُشفَّر كلمات المرور لدى الخادم باستخدام bcrypt. يخضع الوصول
        إلى لوحة الإدارة لصلاحيات مبنية على الدور، وتُسجَّل جميع العمليات التي تُعدّل بيانات الموظفين.
      </P>

      <H2>9. حقوقك</H2>
      <Ul>
        <li>الاطلاع — يمكنك مراجعة سجلاتك داخل التطبيق في أي وقت.</li>
        <li>التصحيح — يمكنك طلب تصحيح أي بيانات غير دقيقة عبر إدارة الموارد البشرية.</li>
        <li>الانسحاب — يمكنك حذف التطبيق من جهازك في أي وقت لإيقاف جمع البيانات من الجهاز. أما السجلات التي يحتفظ بها صاحب العمل لأغراض الامتثال القانوني فتبقى محفوظة وفقاً للمدد الموضحة أعلاه.</li>
      </Ul>
      <P>
        تُوجَّه الطلبات المتعلقة ببياناتك إلى إدارة الموارد البشرية لدى صاحب العمل ابتداءً، أو إلى{' '}
        <a className="text-blue-700 underline" href="mailto:dev@pulsejo.com">dev@pulsejo.com</a>{' '}
        للدعم التقني.
      </P>

      <H2>10. الأطفال</H2>
      <P>
        المنصة مخصصة للبالغين العاملين لدى المؤسسات المشتركة، وغير موجهة إلى الأطفال.
      </P>

      <H2>11. التعديلات على هذه السياسة</H2>
      <P>
        قد نحدّث هذه السياسة من وقت لآخر. تُبلَّغ التعديلات الجوهرية من خلال التطبيق أو من قِبل صاحب العمل،
        ويُبيّن تاريخ «آخر تحديث» في أعلى الصفحة موعد سريان النسخة الحالية.
      </P>

      <H2>12. التواصل</H2>
      <P>
        Pulse International<br />
        عمّان، الأردن<br />
        البريد الإلكتروني: <a className="text-blue-700 underline" href="mailto:dev@pulsejo.com">dev@pulsejo.com</a>
      </P>
    </>
  )
}
