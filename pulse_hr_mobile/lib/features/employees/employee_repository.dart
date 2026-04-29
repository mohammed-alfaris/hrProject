import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';

class EmployeeRepository {
  final Dio _dio;
  EmployeeRepository(this._dio);

  Future<Map<String, dynamic>> me() async {
    final r = await _dio.get('/employees/me');
    return (r.data as Map).cast<String, dynamic>();
  }

  Future<List<Map<String, dynamic>>> myPayslipHistory() async {
    final r = await _dio.get('/employees/me/payslip-history');
    return (r.data['payslips'] as List).cast<Map<String, dynamic>>();
  }
}

final employeeRepoProvider = Provider<EmployeeRepository>((ref) => EmployeeRepository(ref.watch(dioProvider)));
