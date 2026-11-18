import { createCrudHooks } from '../../lib/crud'
import type { CreateUserRequest, UpdateUserRequest, UserDto } from '../../types/api'

export const userHooks = createCrudHooks<UserDto, CreateUserRequest, UpdateUserRequest>('users')
