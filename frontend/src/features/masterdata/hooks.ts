import { createCrudHooks } from '../../lib/crud'
import type {
  CategoryDto,
  ContractDto,
  DepartmentDto,
  LocationDto,
  SaveCategoryRequest,
  SaveContractRequest,
  SaveDepartmentRequest,
  SaveLocationRequest,
  SaveVendorRequest,
  VendorDto,
} from '../../types/api'

export const departmentHooks = createCrudHooks<DepartmentDto, SaveDepartmentRequest>('departments')
export const locationHooks = createCrudHooks<LocationDto, SaveLocationRequest>('locations')
export const categoryHooks = createCrudHooks<CategoryDto, SaveCategoryRequest>('categories')
export const vendorHooks = createCrudHooks<VendorDto, SaveVendorRequest>('vendors')
export const contractHooks = createCrudHooks<ContractDto, SaveContractRequest>('contracts')

/** The API's largest page: enough to fill a drop-down with every option. */
export const ALL_OPTIONS = { pageSize: 500 } as const
