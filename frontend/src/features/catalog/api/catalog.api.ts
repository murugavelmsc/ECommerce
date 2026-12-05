import { apiRequest } from '../../../lib/apiClient';

export type ProductVariantSummary = {
  id: string;
  name: string;
  sku: string;
  price?: number | null;
  discountPercentage?: number | null;
  stockQuantity: number;
  isActive: boolean;
};

export type ProductImageSummary = {
  id: string;
  url: string;
  altText?: string | null;
  sortOrder: number;
};

export type ProductSummary = {
  id: string;
  sku?: string;
  name: string;
  brand?: string;
  slug: string;
  price: number;
  effectivePrice?: number;
  discountPercentage?: number;
  cardOffer?: string | null;
  currency: string;
  imageUrl?: string;
  stockStatus: 'in-stock' | 'out-of-stock';
  stockQuantity?: number;
  description?: string;
  isFeatured?: boolean;
  categoryId?: string;
  averageRating?: number;
  reviewCount?: number;
  sellerName?: string;
  sellerContactEmail?: string;
  estimatedDeliveryDays?: number;
  publicationStatus?: 'Draft' | 'Published' | 'Archived';
  seoTitle?: string | null;
  seoDescription?: string | null;
  variants?: ProductVariantSummary[];
  images?: ProductImageSummary[];
};

export type ProductDetail = ProductSummary & {
  sku: string;
  description: string;
  stockQuantity: number;
  isFeatured: boolean;
  isActive: boolean;
  categoryId: string;
  effectivePrice: number;
  discountPercentage: number;
  cardOffer?: string | null;
  publicationStatus: 'Draft' | 'Published' | 'Archived';
  seoTitle?: string | null;
  seoDescription?: string | null;
};

export type CatalogFilters = {
  minPrice?: number;
  maxPrice?: number;
  brand?: string;
  minDiscount?: number;
  minRating?: number;
  categoryId?: string;
  inStockOnly?: boolean;
};

export async function getFeaturedProducts(): Promise<ProductSummary[]> {
  return apiRequest<ProductSummary[]>('/api/v1/catalog/featured');
}

export async function searchProducts(
  search: string,
  sortBy: 'featured' | 'price_asc' | 'price_desc' | 'name_asc' = 'featured',
  page = 1,
  pageSize = 3,
  filters: CatalogFilters = {},
): Promise<ProductSummary[]> {
  const normalized = search.trim();

  const query = new URLSearchParams({
    q: normalized,
    sortBy,
    page: String(page),
    pageSize: String(pageSize),
  });

  if (filters.minPrice !== undefined) query.set('minPrice', String(filters.minPrice));
  if (filters.maxPrice !== undefined) query.set('maxPrice', String(filters.maxPrice));
  if (filters.brand) query.set('brand', filters.brand);
  if (filters.minDiscount !== undefined) query.set('minDiscount', String(filters.minDiscount));
  if (filters.minRating !== undefined) query.set('minRating', String(filters.minRating));
  if (filters.categoryId) query.set('categoryId', filters.categoryId);
  if (filters.inStockOnly) query.set('inStockOnly', 'true');

  return apiRequest<ProductSummary[]>(`/api/v1/catalog/search?${query.toString()}`);
}

export async function getCatalogBrands(): Promise<string[]> {
  return apiRequest<string[]>('/api/v1/catalog/brands');
}

export async function getProductByIdOrSlug(idOrSlug: string): Promise<ProductDetail> {
  return apiRequest<ProductDetail>(`/api/v1/catalog/${encodeURIComponent(idOrSlug)}`);
}
