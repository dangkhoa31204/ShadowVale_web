import type { UserDto } from '../api/contracts';
import type { Role, User } from '../../types/user';
// Chuyen thong tin API sang mo hinh nguoi dung.
export function userFromApi(dto: UserDto): User {
  const role = dto.role.toLowerCase() as Role;
  if (!dto.isActive || !['admin', 'designer', 'analyst'].includes(role)) throw new Error('This account cannot access the portal.');
  return { id: dto.id, username: dto.username, fullName: dto.fullName, callsign: dto.fullName?.trim() || dto.username, email: dto.email, role, createdAt: dto.createdAt };
}
