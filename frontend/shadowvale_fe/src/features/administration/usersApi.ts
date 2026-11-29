import { axiosClient } from '../../services/api/axiosClient';
import type { CreateUserRequest, UpdateUserRequest, UserDto, PagedResultOfUserDto } from '../../services/api/contracts';
export interface UserFilters { search?: string; role?: string; isActive?: boolean; page?: number; pageSize?: number }
export const usersApi = {
  // Lay danh sach tai khoan theo bo loc.
  list: async (filters: UserFilters = {}, signal?: AbortSignal) => (await axiosClient.get<PagedResultOfUserDto>('/users', { params: { ...filters, page: filters.page || 1, pageSize: filters.pageSize || 20 }, signal })).data,
  // Lay noi dung chi tiet theo ID.
  details: async (id: string) => (await axiosClient.get<UserDto>('/users/' + encodeURIComponent(id))).data,
  // Gui yeu cau tao tai khoan.
  create: async (request: CreateUserRequest) => (await axiosClient.post<UserDto>('/users', request)).data,
  // Gui yeu cau cap nhat tai khoan.
  update: async (id: string, request: UpdateUserRequest) => (await axiosClient.put<UserDto>('/users/' + encodeURIComponent(id), request)).data,
  // Dat lai mat khau tai khoan.
  resetPassword: async (id: string, newPassword: string) => { await axiosClient.put('/users/' + encodeURIComponent(id) + '/password', { newPassword }); },
};
