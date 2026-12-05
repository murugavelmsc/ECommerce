import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import { apiDownload, apiRequest, clearAuthToken, hasAuthToken, resolveApiAssetUrl, setAuthToken } from './lib/apiClient';
import {
  getCatalogBrands,
  getProductByIdOrSlug,
  searchProducts,
  type CatalogFilters,
  type ProductDetail,
  type ProductImageSummary,
  type ProductSummary,
  type ProductVariantSummary,
} from './features/catalog/api/catalog.api';
import './App.css';

const guestCustomerStorageKey = 'marketmate-guest-customer-id';

const categoryPills = [
  { label: 'All products', search: '' },
  { label: 'Lighting', search: 'lighting' },
  { label: 'Seating', search: 'seating' },
  { label: 'Workspace', search: 'workspace' },
];

const shopCategories = [
  { id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', title: 'Lighting', subtitle: 'Warm light, considered design', search: 'lighting', icon: '✦', tone: 'sand' },
  { id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', title: 'Seating', subtitle: 'A more comfortable everyday', search: 'seating', icon: '◒', tone: 'sage' },
  { id: 'cccccccc-cccc-cccc-cccc-cccccccccccc', title: 'Workspace', subtitle: 'Make room for good ideas', search: 'workspace', icon: '⌂', tone: 'clay' },
];
type PublicationStatus = 'Draft' | 'Published' | 'Archived';

const promoDeals = [
  { title: 'Made for your space', subtitle: 'Thoughtful finds for home and work', accent: 'orange', search: '' },
  { title: 'Easy to explore', subtitle: 'Search, filter, and compare', accent: 'blue', search: 'lighting' },
  { title: 'Shop with confidence', subtitle: 'Clear stock and order details', accent: 'green', search: 'chair' },
];

const fallbackProducts: ProductSummary[] = [
  {
    id: '11111111-1111-1111-1111-111111111111',
    name: 'Aurora Lamp',
    slug: 'aurora-lamp',
    price: 129.99,
    currency: 'USD',
    stockStatus: 'in-stock',
    imageUrl: 'https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?auto=format&fit=crop&w=900&q=80',
  },
  {
    id: '22222222-2222-2222-2222-222222222222',
    name: 'Orbit Chair',
    slug: 'orbit-chair',
    price: 249,
    currency: 'USD',
    stockStatus: 'in-stock',
    imageUrl: 'https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?auto=format&fit=crop&w=900&q=80',
  },
  {
    id: '33333333-3333-3333-3333-333333333333',
    name: 'Harbor Desk',
    slug: 'harbor-desk',
    price: 498.5,
    currency: 'USD',
    stockStatus: 'out-of-stock',
    imageUrl: 'https://images.unsplash.com/photo-1497366754035-f200968a6e72?auto=format&fit=crop&w=900&q=80',
  },
];

const defaultAdminForm = {
  id: '',
  sku: '',
  name: 'Arlo Shelf',
  brand: 'MarketMate',
  slug: 'arlo-shelf',
  price: 199,
  discountPercentage: 0,
  cardOffer: '',
  categoryId: shopCategories[0].id,
  stockQuantity: 10,
  description: 'Warm, modular shelving for modern living spaces.',
  imageUrl: 'https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?auto=format&fit=crop&w=900&q=80',
  sellerName: 'MarketMate Home',
  sellerContactEmail: 'support@shop.local',
  estimatedDeliveryDays: 5,
  isFeatured: true,
  publicationStatus: 'Draft' as PublicationStatus,
  seoTitle: '',
  seoDescription: '',
  variants: [] as Array<{
    id: string;
    name: string;
    sku: string;
    price: number | null;
    discountPercentage: number | null;
    stockQuantity: number;
    isActive: boolean;
  }>,
};

type PricingQuote = {
  currency: string;
  countryCode: string;
  subtotalAmount: number;
  promotionDiscountAmount: number;
  couponCode?: string | null;
  shippingAmount: number;
  shippingOptionId: string;
  shippingMethod: string;
  estimatedDeliveryDays: number;
  taxRatePercentage: number;
  taxAmount: number;
  totalAmount: number;
};

type AdminPromotion = {
  id: string;
  code: string;
  discountType: 'Percentage' | 'FixedAmount';
  discountValue: number;
  minimumSubtotal: number;
  currency: string;
  maximumRedemptions: number | null;
  redemptionCount: number;
  maximumRedemptionsPerCustomer: number;
  startsAtUtc: string;
  endsAtUtc: string | null;
  isActive: boolean;
};

type ShippingOption = {
  id: string;
  countryCode: string;
  currency: string;
  name: string;
  fee: number;
  estimatedDeliveryDays: number;
  isActive?: boolean;
};

type AdminShippingOption = ShippingOption & { isActive: boolean };

type AdminTaxRule = {
  id: string;
  countryCode: string;
  currency: string;
  taxRatePercentage: number;
  shippingFee: number;
  isActive: boolean;
};

const emptyAddressForm: CustomerAddressForm = {
  label: 'Home',
  recipientName: '',
  phone: '',
  line1: '',
  line2: '',
  city: '',
  stateOrRegion: '',
  postalCode: '',
  countryCode: 'US',
  currencyPreference: 'USD',
  isDefault: false,
};

function getProductCategoryName(categoryId?: string): string {
  return shopCategories.find((category) => category.id === categoryId)?.title ?? 'Home & living';
}

function getProductEffectivePrice(product: ProductSummary, variant?: ProductVariantSummary): number {
  const price = variant?.price ?? product.price;
  const discount = variant?.discountPercentage ?? product.discountPercentage ?? 0;
  return variant
    ? Math.round(price * (1 - discount / 100) * 100) / 100
    : product.effectivePrice ?? Math.round(price * (1 - discount / 100) * 100) / 100;
}

type AuthMode = 'login' | 'register' | 'forgot' | 'reset' | 'resend';

type AuthUser = {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  role: string;
};

type WishlistApiItem = {
  productId: string;
  name: string;
  slug: string;
  price: number;
  effectivePrice: number;
  discountPercentage: number;
  currency: string;
  imageUrl: string;
  stockStatus: 'in-stock' | 'out-of-stock';
  isAvailable: boolean;
  averageRating: number;
  reviewCount: number;
  variants: ProductVariantSummary[];
};

type SavedProduct = ProductSummary & { isAvailable: boolean };
type WishlistMergeResponse = {
  items: WishlistApiItem[];
  unavailableProductIds: string[];
};

function mapWishlistItems(items: WishlistApiItem[]): Record<string, SavedProduct> {
  return Object.fromEntries(items.map((item) => [
    item.productId,
    {
      id: item.productId,
      name: item.name,
      slug: item.slug,
      price: item.price,
      effectivePrice: item.effectivePrice,
      discountPercentage: item.discountPercentage,
      currency: item.currency,
      imageUrl: item.imageUrl,
      stockStatus: item.stockStatus,
      averageRating: item.averageRating,
      reviewCount: item.reviewCount,
      variants: item.variants,
      isAvailable: item.isAvailable,
    },
  ]));
}

const scrollToSection = (sectionId: string) => {
  document.getElementById(sectionId)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
};

function readWishlist(): string[] {
  try {
    const saved = localStorage.getItem('marketmate-wishlist');
    const parsed: unknown = saved ? JSON.parse(saved) : [];
    return Array.isArray(parsed) && parsed.every((value): value is string => typeof value === 'string')
      ? parsed
      : [];
  } catch {
    return [];
  }
}

function readRecentlyViewed(): ProductSummary[] {
  try {
    const saved = localStorage.getItem('marketmate-recently-viewed');
    const parsed: unknown = saved ? JSON.parse(saved) : [];
    return Array.isArray(parsed) ? parsed.filter((item): item is ProductSummary =>
      typeof item === 'object' && item !== null && typeof (item as ProductSummary).id === 'string'
    ).slice(0, 4) : [];
  } catch {
    return [];
  }
}

function readSearchHistory(): string[] {
  try {
    const saved = localStorage.getItem('marketmate-search-history');
    const parsed: unknown = saved ? JSON.parse(saved) : [];
    return Array.isArray(parsed)
      ? parsed.filter((item): item is string => typeof item === 'string').slice(0, 5)
      : [];
  } catch {
    return [];
  }
}

function getOrCreateGuestCustomerId(): string {
  try {
    const storedId = localStorage.getItem(guestCustomerStorageKey);
    if (storedId && /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(storedId)) {
      return storedId;
    }

    const guestId = crypto.randomUUID();
    localStorage.setItem(guestCustomerStorageKey, guestId);
    return guestId;
  } catch {
    return '11111111-1111-4111-8111-111111111111';
  }
}

type AuthResponse = {
  token: string | null;
  user: AuthUser;
  emailVerificationRequired?: boolean;
};

type CartItem = {
  id: string;
  productId: string;
  productName: string;
  unitPrice: number;
  quantity: number;
  currency: string;
  productVariantId?: string | null;
  variantName?: string | null;
};

type CartSummary = {
  customerId: string;
  items: CartItem[];
  totalAmount: number;
  currency: string;
};

type OrderSummary = {
  orderId: string;
  orderNumber: string;
  status: string;
  email: string;
  shippingAddress: string;
  totalAmount: number;
  currency: string;
  subtotalAmount?: number;
  promotionDiscountAmount?: number;
  couponCode?: string | null;
  shippingAmount?: number;
  taxRatePercentage?: number;
  taxAmount?: number;
  paymentMethod?: string;
  paymentProvider?: string;
  createdAtUtc?: string;
  shippingRecipientName?: string | null;
  shippingPhone?: string | null;
  destinationCountryCode?: string | null;
  destinationCurrencyPreference?: string;
  estimatedDeliveryAtUtc?: string | null;
  carrierName?: string | null;
  trackingNumber?: string | null;
  trackingUrl?: string | null;
  statusHistory?: Array<{
    id: string;
    status: string;
    description: string;
    location?: string | null;
    occurredAtUtc: string;
  }>;
  shipments?: OrderShipment[];
  shippingMethod?: string;
  adjustments?: Array<{
    id: string;
    type: string;
    amount: number;
    currency: string;
    reason: string;
    createdAtUtc: string;
  }> | null;
  items: Array<{
    id: string;
    productName: string;
    unitPrice: number;
    quantity: number;
    currency: string;
    sellerName?: string;
    sellerContactEmail?: string;
    productVariantId?: string | null;
    variantName?: string | null;
    variantSku?: string | null;
    sku?: string | null;
    originalUnitPrice?: number;
    productDiscountAmount?: number;
    promotionDiscountAmount?: number;
    taxAmount?: number;
  }>;
};

type OrderShipment = {
  shipmentId: string;
  sellerName: string;
  sellerContactEmail: string;
  status: string;
  carrierName?: string | null;
  trackingNumber?: string | null;
  trackingUrl?: string | null;
  labelUrl?: string | null;
  estimatedDeliveryAtUtc?: string | null;
  createdAtUtc: string;
  items: Array<{ orderItemId: string; productName: string; quantity: number; variantName?: string | null }>;
  statusHistory: Array<{
    id: string;
    status: string;
    description: string;
    location?: string | null;
    occurredAtUtc: string;
  }>;
};

type AdminPayment = {
  paymentId: string;
  orderId: string;
  provider: string;
  status: string;
  amount: number;
  refundedAmount: number;
  currency: string;
  checkoutUrl?: string | null;
  failureCode?: string | null;
  failureDescription?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  transactions: Array<{
    id: string;
    type: string;
    status: string;
    amount: number;
    currency: string;
    description?: string | null;
    occurredAtUtc: string;
  }>;
  refunds: Array<{
    refundId: string;
    amount: number;
    currency: string;
    status: string;
    reason: string;
    createdAtUtc: string;
  }>;
};

type CustomerAddress = {
  id: string;
  label: string;
  recipientName: string;
  phone: string;
  line1: string;
  line2?: string | null;
  city: string;
  stateOrRegion: string;
  postalCode: string;
  countryCode: string;
  currencyPreference: string;
  isDefault: boolean;
};

type CustomerAddressForm = Omit<CustomerAddress, 'id'>;

type AdminFulfillmentForm = {
  status: string;
  carrierName: string;
  trackingNumber: string;
  trackingUrl: string;
  labelUrl: string;
  estimatedDeliveryDate: string;
  description: string;
  location: string;
};

const orderProgressSteps = [
  { status: 'paid', label: 'Order placed' },
  { status: 'processing', label: 'Processing' },
  { status: 'shipped', label: 'Shipped' },
  { status: 'delivered', label: 'Delivered' },
];

function getOrderStatusLabel(status: string): string {
  switch (status.toLowerCase()) {
    case 'pendingpayment':
      return 'Pending payment';
    case 'paid':
      return 'Order placed';
    case 'confirmed':
      return 'Confirmed';
    case 'paymentfailed':
      return 'Payment failed';
    case 'razorpay':
      return 'Razorpay';
    default:
      return status;
  }
}

function formatOrderDate(value: string | undefined, options?: Intl.DateTimeFormatOptions): string {
  const date = new Date(value ?? '');
  return Number.isNaN(date.getTime())
    ? 'Date unavailable'
    : date.toLocaleString(undefined, options);
}

function toLocalDateTimeInput(value: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '';
  date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
  return date.toISOString().slice(0, 16);
}

type AuditLog = {
  id: string;
  actorEmail: string;
  actorRole: string;
  action: string;
  entityType: string;
  entityId: string;
  details: string;
  correlationId: string;
  occurredAtUtc: string;
};

type AdminSecurityEvent = {
  id: string;
  eventType: string;
  actorId?: string | null;
  outcome: string;
  details: string;
  ipAddress?: string | null;
  correlationId: string;
  occurredAtUtc: string;
};

type BackgroundJobOperationsStatus = {
  pendingNotifications: number;
  processingNotifications: number;
  failedNotifications: number;
  unprocessedOutboxMessages: number;
  paymentReconciliationScheduled: boolean;
  paymentReconciliationIntervalMinutes: number;
  lastPaymentReconciliationAtUtc?: string | null;
  lastPaymentReconciliationStatus?: string | null;
  lastPaymentReconciliationMismatches?: number | null;
};

type ProductReview = {
  id: string;
  productId: string;
  productName: string;
  customerId: string;
  customerName: string;
  rating: number;
  title: string;
  comment: string;
  verifiedPurchase: boolean;
  isVisible: boolean;
  createdAtUtc: string;
};

type ProductReviewSummary = {
  productId: string;
  averageRating: number;
  totalReviews: number;
  items: ProductReview[];
};

type CustomerReturnRequest = {
  id: string;
  orderId: string;
  orderNumber: string;
  status: string;
  reason: string;
  evidenceUrl?: string | null;
  decisionNote?: string | null;
  inspectionNote?: string | null;
  createdAtUtc: string;
  items: Array<{
    returnItemId: string;
    orderItemId: string;
    productName: string;
    variantName?: string | null;
    quantity: number;
    inspectionCondition?: string | null;
    restock?: boolean;
    restockApplied?: boolean;
  }>;
  statusHistory: Array<{
    id: string;
    status: string;
    description: string;
    occurredAtUtc: string;
  }>;
};

type AdminNotificationTemplate = {
  id: string;
  key: string;
  subjectTemplate: string;
  bodyTemplate: string;
  isEnabled: boolean;
  updatedAtUtc: string;
};

type AdminNotificationLog = {
  jobId: string;
  templateKey: string;
  recipient: string;
  jobStatus: string;
  attemptCount: number;
  createdAtUtc: string;
  deliveredAtUtc?: string | null;
  lastError?: string | null;
  attempts: Array<{ attemptNumber: number; status: string; error?: string | null; occurredAtUtc: string }>;
};

type AdminReport = {
  from: string;
  to: string;
  totalsByCurrency: Array<{
    currency: string;
    grossSales: number;
    discounts: number;
    tax: number;
    shipping: number;
    netSales: number;
    refunds: number;
  }>;
  topProducts: Array<{ productId: string; productName: string; unitsSold: number; grossSales: number; currency: string }>;
  categorySales: Array<{ categoryId: string | null; categoryName: string; unitsSold: number; grossSales: number; currency: string }>;
  ordersByStatus: Array<{ status: string; count: number }>;
  paymentFailures: Array<{ currency: string; count: number; amount: number }>;
  fulfillmentDelays: Array<{
    orderId: string;
    shipmentId: string | null;
    orderNumber: string;
    sellerName: string;
    status: string;
    estimatedDeliveryAtUtc: string | null;
    currency: string;
  }>;
};

type ContentBlock = { type: string; text: string; imageUrl?: string | null; linkUrl?: string | null };
type AdminContentPage = {
  id: string;
  slug: string;
  title: string;
  summary: string;
  blocks: ContentBlock[];
  status: 'Draft' | 'Scheduled' | 'Published';
  scheduledAtUtc: string | null;
  publishedAtUtc: string | null;
  updatedAtUtc: string;
  version: number;
};
type ContentPageVersion = {
  id: string;
  version: number;
  actorId: string;
  changeReason: string;
  createdAtUtc: string;
};
type SupportMessage = {
  id: string;
  authorId: string;
  authorRole: string;
  body: string;
  isInternal: boolean;
  createdAtUtc: string;
};
type SupportTimelineEvent = { source: string; status: string; description: string; occurredAtUtc: string };
type SupportTicket = {
  id: string;
  ticketNumber: string;
  customerId: string;
  customerName: string;
  customerEmail: string;
  orderId: string | null;
  subject: string;
  status: string;
  priority: string;
  assignedToId: string | null;
  escalatedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  order: {
    id: string;
    orderNumber: string;
    status: string;
    createdAtUtc: string;
    totalAmount: number;
    currency: string;
    paymentStatuses: string[];
    shipmentStatuses: string[];
    orderTimeline: SupportTimelineEvent[];
    paymentTimeline: SupportTimelineEvent[];
    shipmentTimeline: SupportTimelineEvent[];
  } | null;
  messages: SupportMessage[];
  statusHistory: Array<{ id: string; status: string; description: string; occurredAtUtc: string }>;
};

type AdminDashboard = {
  totalCustomers: number;
  activeProducts: number;
  totalOrders: number;
  pendingOrders: number;
  paidRevenue: number;
  averageRating: number;
  totalReviews: number;
  lowStockProducts: Array<{ id: string; name: string; stockQuantity: number; price: number }>;
  revenueByDay: Array<{ date: string; revenue: number }>;
  ordersByStatus: Array<{ status: string; count: number }>;
  recentReviews: ProductReview[];
};

type AdminInventoryStock = {
  productId: string;
  productVariantId?: string | null;
  productName: string;
  sku: string;
  stockQuantity: number;
};

type CheckoutStep = 'cart' | 'delivery' | 'payment' | 'confirmation';
type PaymentMethod = 'online' | 'cashondelivery';
type PortalPage = 'account' | 'help';
type CustomerPage = 'home' | 'wishlist' | 'bag' | 'orders' | 'account' | 'addresses' | 'help' | 'support';

const customerPages: CustomerPage[] = ['wishlist', 'bag', 'orders', 'account', 'addresses', 'help', 'support'];

function getCustomerPageFromHash(hash: string): CustomerPage | null {
  const page = hash.match(/^#customer\/([a-z]+)$/)?.[1];
  return customerPages.includes(page as CustomerPage) ? page as CustomerPage : null;
}

const paymentMethodOptions: Array<{
  value: PaymentMethod;
  title: string;
  description: string;
}> = [
  { value: 'online', title: 'Online payment', description: 'Secure checkout with Razorpay: UPI, cards, and net banking' },
  { value: 'cashondelivery', title: 'Cash on delivery', description: 'Pay when your order arrives' },
];
const availablePaymentOptions = paymentMethodOptions;

function getPaymentMethodLabel(value?: string): string {
  const method = paymentMethodOptions.find((option) => option.value === value?.toLowerCase());
  return method?.title ?? value ?? 'Not provided';
}

function getHttpsTrackingUrl(value?: string | null): string | null {
  if (!value) return null;
  try {
    const url = new URL(value);
    return url.protocol === 'https:' ? url.href : null;
  } catch {
    return null;
  }
}

function App() {
  const [customerId] = useState(getOrCreateGuestCustomerId);
  const [customerPage, setCustomerPage] = useState<CustomerPage>(
    () => getCustomerPageFromHash(window.location.hash) ?? 'home',
  );
  const [products, setProducts] = useState<ProductSummary[]>(fallbackProducts);
  const [cart, setCart] = useState<CartSummary | null>(null);
  const [orders, setOrders] = useState<OrderSummary[]>([]);
  const [orderHistoryError, setOrderHistoryError] = useState<string | null>(null);
  const [returnRequests, setReturnRequests] = useState<CustomerReturnRequest[]>([]);
  const [returnError, setReturnError] = useState<string | null>(null);
  const [returnMessage, setReturnMessage] = useState<string | null>(null);
  const [returnItemForm, setReturnItemForm] = useState<{
    orderId: string;
    orderItemId: string;
    productName: string;
    maxQuantity: number;
  } | null>(null);
  const [returnQuantity, setReturnQuantity] = useState('1');
  const [returnReason, setReturnReason] = useState('');
  const [isSubmittingReturn, setIsSubmittingReturn] = useState(false);
  const [expandedOrderIds, setExpandedOrderIds] = useState<string[]>([]);
  const [cancellingOrderId, setCancellingOrderId] = useState<string | null>(null);
  const [authMode, setAuthMode] = useState<AuthMode>('login');
  const [passwordResetToken, setPasswordResetToken] = useState<string | null>(null);
  const [authMessage, setAuthMessage] = useState<string | null>(null);
  const [showBackToTop, setShowBackToTop] = useState(false);
  const [apiStatus, setApiStatus] = useState<'checking' | 'ready' | 'unavailable'>('checking');
  const [checkoutMessage, setCheckoutMessage] = useState<string | null>(null);
  const [checkoutStep, setCheckoutStep] = useState<CheckoutStep>('cart');
  const [selectedPaymentMethod, setSelectedPaymentMethod] = useState<PaymentMethod>('online');
  const [shippingOptions, setShippingOptions] = useState<ShippingOption[]>([]);
  const [selectedShippingOptionId, setSelectedShippingOptionId] = useState('');
  const [termsAccepted, setTermsAccepted] = useState(false);
  const [isSubmittingOrder, setIsSubmittingOrder] = useState(false);
  const [placedOrder, setPlacedOrder] = useState<OrderSummary | null>(null);
  const [paymentMessage, setPaymentMessage] = useState<string | null>(null);
  const [portalPage, setPortalPage] = useState<PortalPage | null>(null);
  const [profileForm, setProfileForm] = useState({ firstName: '', lastName: '' });
  const [profileMessage, setProfileMessage] = useState<string | null>(null);
  const [isSavingProfile, setIsSavingProfile] = useState(false);
  const [emailChange, setEmailChange] = useState('');
  const [emailChangeMessage, setEmailChangeMessage] = useState<string | null>(null);
  const [isRequestingEmailChange, setIsRequestingEmailChange] = useState(false);
  const [deliveryForm, setDeliveryForm] = useState({
    email: '',
    fullName: '',
    phone: '',
    address: '',
    city: '',
    postalCode: '',
    countryCode: 'US',
  });
  const [customerAddresses, setCustomerAddresses] = useState<CustomerAddress[]>([]);
  const [selectedAddressId, setSelectedAddressId] = useState('');
  const [addressForm, setAddressForm] = useState<CustomerAddressForm>(emptyAddressForm);
  const [editingAddressId, setEditingAddressId] = useState<string | null>(null);
  const [addressMessage, setAddressMessage] = useState<string | null>(null);
  const [addressError, setAddressError] = useState<string | null>(null);
  const [isSavingAddress, setIsSavingAddress] = useState(false);
  const [searchTerm, setSearchTerm] = useState('');
  const [showSearchSuggestions, setShowSearchSuggestions] = useState(false);
  const [searchHistory, setSearchHistory] = useState<string[]>(readSearchHistory);
  const [sortBy, setSortBy] = useState<'featured' | 'price_asc' | 'price_desc' | 'name_asc'>('featured');
  const [priceFilter, setPriceFilter] = useState('all');
  const [minimumPrice, setMinimumPrice] = useState('');
  const [maximumPrice, setMaximumPrice] = useState('');
  const [inStockOnly, setInStockOnly] = useState(false);
  const [selectedBrand, setSelectedBrand] = useState('');
  const [minimumRating, setMinimumRating] = useState('');
  const [minimumDiscount, setMinimumDiscount] = useState('');
  const [selectedCategoryId, setSelectedCategoryId] = useState('');
  const [catalogBrands, setCatalogBrands] = useState<string[]>([]);
  const [catalogFilterError, setCatalogFilterError] = useState<string | null>(null);
  const [catalogError, setCatalogError] = useState<string | null>(null);
  const [wishlist, setWishlist] = useState<string[]>(readWishlist);
  const [savedProducts, setSavedProducts] = useState<Record<string, SavedProduct>>({});
  const [catalogView, setCatalogView] = useState<'grid' | 'list'>('grid');
  const [compareList, setCompareList] = useState<ProductSummary[]>([]);
  const [recentlyViewed, setRecentlyViewed] = useState<ProductSummary[]>(readRecentlyViewed);
  const [reviews, setReviews] = useState<Record<string, ProductReviewSummary>>({});
  const [reviewRating, setReviewRating] = useState(5);
  const [reviewTitle, setReviewTitle] = useState('');
  const [reviewText, setReviewText] = useState('');
  const [reviewError, setReviewError] = useState<string | null>(null);
  const [isSubmittingReview, setIsSubmittingReview] = useState(false);
  const [couponMessage, setCouponMessage] = useState<string | null>(null);
  const [couponCode, setCouponCode] = useState('');
  const [pricingQuote, setPricingQuote] = useState<PricingQuote | null>(null);
  const [isQuotingPrice, setIsQuotingPrice] = useState(false);
  const [compareNotice, setCompareNotice] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const [selectedProduct, setSelectedProduct] = useState<ProductDetail | null>(null);
  const [selectedProductVariantId, setSelectedProductVariantId] = useState('');
  const [selectedProductImageIndex, setSelectedProductImageIndex] = useState(0);
  const [showAdmin, setShowAdmin] = useState(false);
  const [adminPage, setAdminPage] = useState('overview');
  const [showSupport, setShowSupport] = useState(false);
  const [showAuth, setShowAuth] = useState(false);
  const [adminProducts, setAdminProducts] = useState<ProductSummary[]>([]);
  const [adminOrders, setAdminOrders] = useState<OrderSummary[]>([]);
  const [adminPayments, setAdminPayments] = useState<AdminPayment[]>([]);
  const [adminPaymentsError, setAdminPaymentsError] = useState<string | null>(null);
  const [adminPaymentsMessage, setAdminPaymentsMessage] = useState<string | null>(null);
  const [adminReturnRequests, setAdminReturnRequests] = useState<CustomerReturnRequest[]>([]);
  const [adminReturnsError, setAdminReturnsError] = useState<string | null>(null);
  const [returnRestockSelection, setReturnRestockSelection] = useState<Record<string, boolean>>({});
  const [adminNotificationTemplates, setAdminNotificationTemplates] = useState<AdminNotificationTemplate[]>([]);
  const [adminNotificationLogs, setAdminNotificationLogs] = useState<AdminNotificationLog[]>([]);
  const [adminNotificationsError, setAdminNotificationsError] = useState<string | null>(null);
  const [adminNotificationsMessage, setAdminNotificationsMessage] = useState<string | null>(null);
  const [adminReport, setAdminReport] = useState<AdminReport | null>(null);
  const [adminReportFrom, setAdminReportFrom] = useState('');
  const [adminReportTo, setAdminReportTo] = useState('');
  const [adminReportError, setAdminReportError] = useState<string | null>(null);
  const [adminContentPages, setAdminContentPages] = useState<AdminContentPage[]>([]);
  const [adminContentHistory, setAdminContentHistory] = useState<ContentPageVersion[]>([]);
  const [adminContentError, setAdminContentError] = useState<string | null>(null);
  const [adminContentMessage, setAdminContentMessage] = useState<string | null>(null);
  const [editingContentPageId, setEditingContentPageId] = useState<string | null>(null);
  const [contentForm, setContentForm] = useState({
    slug: '',
    title: '',
    summary: '',
    text: '',
    imageUrl: '',
    linkUrl: '',
    status: 'Draft' as AdminContentPage['status'],
    scheduledAtUtc: '',
    changeReason: '',
  });
  const [contentPagePreview, setContentPagePreview] = useState(false);
  const [publicContentPages, setPublicContentPages] = useState<AdminContentPage[]>([]);
  const [publicContentError, setPublicContentError] = useState<string | null>(null);
  const [selectedContentPage, setSelectedContentPage] = useState<AdminContentPage | null>(null);
  const [customerSupportTickets, setCustomerSupportTickets] = useState<SupportTicket[]>([]);
  const [customerSupportError, setCustomerSupportError] = useState<string | null>(null);
  const [customerSupportMessage, setCustomerSupportMessage] = useState<string | null>(null);
  const [supportTicketForm, setSupportTicketForm] = useState({ subject: '', orderId: '', body: '' });
  const [supportReplyForms, setSupportReplyForms] = useState<Record<string, string>>({});
  const [adminSupportTickets, setAdminSupportTickets] = useState<SupportTicket[]>([]);
  const [adminSupportQuery, setAdminSupportQuery] = useState('');
  const [adminSupportStatus, setAdminSupportStatus] = useState('');
  const [adminSupportOrderQuery, setAdminSupportOrderQuery] = useState('');
  const [adminSupportOrderResults, setAdminSupportOrderResults] = useState<Array<{
    id: string; orderNumber: string; customerName: string; customerEmail: string; status: string;
    createdAtUtc: string; totalAmount: number; currency: string; paymentStatuses: string[]; shipmentStatuses: string[];
    orderTimeline: SupportTimelineEvent[]; paymentTimeline: SupportTimelineEvent[]; shipmentTimeline: SupportTimelineEvent[];
  }>>([]);
  const [selectedAdminSupportTicketId, setSelectedAdminSupportTicketId] = useState<string | null>(null);
  const [supportAssigneeId, setSupportAssigneeId] = useState('');
  const [adminSupportReply, setAdminSupportReply] = useState('');
  const [adminSupportInternalNote, setAdminSupportInternalNote] = useState(false);
  const [adminSupportError, setAdminSupportError] = useState<string | null>(null);
  const [adminSupportMessage, setAdminSupportMessage] = useState<string | null>(null);
  const [refundForm, setRefundForm] = useState({ paymentId: '', amount: '', reason: '' });
  const [submittingRefundId, setSubmittingRefundId] = useState<string | null>(null);
  const [isReconcilingPayments, setIsReconcilingPayments] = useState(false);
  const [adminFulfillmentForms, setAdminFulfillmentForms] = useState<Record<string, AdminFulfillmentForm>>({});
  const [savingShipmentId, setSavingShipmentId] = useState<string | null>(null);
  const [adminDashboard, setAdminDashboard] = useState<AdminDashboard | null>(null);
  const [adminDashboardError, setAdminDashboardError] = useState<string | null>(null);
  const [adminLowStock, setAdminLowStock] = useState<AdminInventoryStock[] | null>(null);
  const [adminInventoryError, setAdminInventoryError] = useState<string | null>(null);
  const [adminAuditLogs, setAdminAuditLogs] = useState<AuditLog[]>([]);
  const [adminAuditError, setAdminAuditError] = useState<string | null>(null);
  const [adminSecurityEvents, setAdminSecurityEvents] = useState<AdminSecurityEvent[]>([]);
  const [adminSecurityEventType, setAdminSecurityEventType] = useState('');
  const [adminSecurityError, setAdminSecurityError] = useState<string | null>(null);
  const [adminAuditFilters, setAdminAuditFilters] = useState({
    action: '',
    entityType: '',
    actorEmail: '',
    entityId: '',
    from: '',
    to: '',
  });
  const [adminSecurityDateRange, setAdminSecurityDateRange] = useState({ from: '', to: '' });
  const [adminBackgroundStatus, setAdminBackgroundStatus] = useState<BackgroundJobOperationsStatus | null>(null);
  const [adminBackgroundError, setAdminBackgroundError] = useState<string | null>(null);
  const [adminPromotions, setAdminPromotions] = useState<AdminPromotion[]>([]);
  const [adminTaxRules, setAdminTaxRules] = useState<AdminTaxRule[]>([]);
  const [adminShippingOptions, setAdminShippingOptions] = useState<AdminShippingOption[]>([]);
  const [pricingAdminError, setPricingAdminError] = useState<string | null>(null);
  const [pricingAdminMessage, setPricingAdminMessage] = useState<string | null>(null);
  const [promotionForm, setPromotionForm] = useState({
    code: '',
    discountType: 'Percentage' as AdminPromotion['discountType'],
    discountValue: 10,
    minimumSubtotal: 0,
    currency: 'USD',
    maximumRedemptions: '',
    maximumRedemptionsPerCustomer: 1,
    durationDays: 30,
  });
  const [taxRuleForm, setTaxRuleForm] = useState({
    countryCode: 'US',
    currency: 'USD',
    taxRatePercentage: 0,
    shippingFee: 0,
    estimatedDeliveryDays: 5,
  });
  const [shippingOptionForm, setShippingOptionForm] = useState({
    countryCode: 'US',
    currency: 'USD',
    name: '',
    fee: 0,
    estimatedDeliveryDays: 5,
  });
  const [adminForm, setAdminForm] = useState(defaultAdminForm);
  const [loggedInUser, setLoggedInUser] = useState<AuthUser | null>(null);
  const [form, setForm] = useState({
    firstName: '',
    lastName: '',
    email: '',
    password: '',
  });

  useEffect(() => {
    setPricingQuote(null);
  }, [cart, selectedAddressId]);

  useEffect(() => {
    if (!showAuth) return;

    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setShowAuth(false);
    };

    document.addEventListener('keydown', closeOnEscape);
    return () => document.removeEventListener('keydown', closeOnEscape);
  }, [showAuth]);

  useEffect(() => {
    if (!portalPage) return;

    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setPortalPage(null);
        setCustomerPage('home');
        window.history.pushState(null, '', '#top');
      }
    };

    document.addEventListener('keydown', closeOnEscape);
    return () => document.removeEventListener('keydown', closeOnEscape);
  }, [portalPage]);

  useEffect(() => {
    if (showAdmin) scrollToSection('admin');
  }, [showAdmin]);

  useEffect(() => {
    if (showSupport) scrollToSection('support-desk');
  }, [showSupport]);

  useEffect(() => {
    const handleScroll = () => setShowBackToTop(window.scrollY > 560);
    const handleSearchShortcut = (event: KeyboardEvent) => {
      if (event.key !== '/' || event.metaKey || event.ctrlKey || event.altKey) return;
      const target = event.target as HTMLElement | null;
      if (target?.matches('input, textarea, select, [contenteditable="true"]')) return;
      event.preventDefault();
      document.querySelector<HTMLInputElement>('input[aria-label="Search products"]')?.focus();
    };
    window.addEventListener('scroll', handleScroll, { passive: true });
    document.addEventListener('keydown', handleSearchShortcut);
    handleScroll();
    return () => {
      window.removeEventListener('scroll', handleScroll);
      document.removeEventListener('keydown', handleSearchShortcut);
    };
  }, []);

  useEffect(() => {
    void apiRequest<AdminContentPage[]>('/api/v1/content/pages')
      .then(setPublicContentPages)
      .catch((error: unknown) => {
        setPublicContentError(error instanceof Error ? error.message : 'Unable to load storefront information pages.');
      });
  }, []);

  useEffect(() => {
    let isActive = true;
    const checkApiStatus = async () => {
      try {
        const status = await apiRequest<{ status: string; database: string; version: string }>('/api/v1/status');
        if (isActive) setApiStatus(status.status === 'operational' ? 'ready' : 'unavailable');
      } catch {
        if (isActive) setApiStatus('unavailable');
      }
    };
    void checkApiStatus();
    const intervalId = window.setInterval(() => void checkApiStatus(), 60_000);
    return () => {
      isActive = false;
      window.clearInterval(intervalId);
    };
  }, []);

  useEffect(() => {
    const productReference = new URLSearchParams(window.location.search).get('product');
    if (!productReference) return;
    let isActive = true;
    void getProductByIdOrSlug(productReference)
      .then((detail) => {
        if (!isActive) return;
        setSelectedProduct(detail);
        setSelectedProductVariantId(detail.variants?.find((variant) => variant.isActive)?.id ?? '');
        setSelectedProductImageIndex(0);
        void loadProductReviews(detail.id);
        window.setTimeout(() => scrollToSection('catalog'), 0);
      })
      .catch(() => {
        if (isActive) setCatalogError('This shared product could not be loaded.');
      });
    return () => {
      isActive = false;
    };
  }, []);

  useEffect(() => {
    if (loggedInUser?.role !== 'Customer') return;

    void apiRequest<SupportTicket[]>('/api/v1/support/tickets')
      .then(setCustomerSupportTickets)
      .catch((error: unknown) => {
        setCustomerSupportError(error instanceof Error ? error.message : 'Unable to load support tickets.');
      });
  }, [loggedInUser]);

  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    const verificationToken = query.get('verify-email');
    const emailChangeToken = query.get('verify-email-change');
    const resetToken = query.get('reset-password');
    if (!verificationToken && !emailChangeToken && !resetToken) return;

    window.history.replaceState({}, '', `${window.location.pathname}${window.location.hash}`);
    setShowAuth(true);
    if (verificationToken) {
      void apiRequest<{ message: string }>('/api/v1/auth/verify-email', {
        method: 'POST',
        body: JSON.stringify({ token: verificationToken }),
      }).then((result) => {
        setAuthMode('login');
        setAuthMessage(result.message);
      }).catch((error: unknown) => {
        setAuthMode('login');
        setAuthMessage(error instanceof Error ? error.message : 'Unable to verify email address.');
      });
    } else if (emailChangeToken) {
      void apiRequest<{ message: string }>('/api/v1/auth/verify-email-change', {
        method: 'POST',
        body: JSON.stringify({ token: emailChangeToken }),
      }).then(async (result) => {
        setAuthMode('login');
        setAuthMessage(result.message);
        if (hasAuthToken()) {
          const user = await apiRequest<AuthUser>('/api/v1/auth/me');
          setLoggedInUser(user);
        }
      }).catch((error: unknown) => {
        setAuthMode('login');
        setAuthMessage(error instanceof Error ? error.message : 'Unable to verify email change.');
      });
    } else if (resetToken) {
      setPasswordResetToken(resetToken);
      setAuthMode('reset');
      setAuthMessage('Choose a new password for your account.');
    }
  }, []);

  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    if (query.get('payment') !== 'razorpay') return;

    const callback = {
      razorpayPaymentLinkId: query.get('razorpay_payment_link_id'),
      razorpayPaymentLinkReferenceId: query.get('razorpay_payment_link_reference_id'),
      razorpayPaymentLinkStatus: query.get('razorpay_payment_link_status'),
      razorpayPaymentId: query.get('razorpay_payment_id'),
      razorpaySignature: query.get('razorpay_signature'),
    };
    window.history.replaceState({}, '', `${window.location.pathname}${window.location.hash}`);

    let savedOrder: OrderSummary | null = null;
    const serializedOrder = sessionStorage.getItem('marketmate-pending-payment-order');
    if (serializedOrder) {
      try {
        savedOrder = JSON.parse(serializedOrder) as OrderSummary;
      } catch {
        sessionStorage.removeItem('marketmate-pending-payment-order');
      }
    }

    void Promise.resolve().then(() => {
      if (savedOrder) {
        setPlacedOrder(savedOrder);
        setCheckoutStep('confirmation');
      }
      if (Object.values(callback).some((value) => !value)) {
        setPaymentMessage('Payment was not completed. Your order remains pending; you can retry payment below.');
        return null;
      }

      setPaymentMessage('Verifying your payment with Razorpay…');
      return apiRequest<{
      paymentId: string;
      orderId: string;
      status: string;
    }>('/api/v1/payments/razorpay/confirm', {
      method: 'POST',
      body: JSON.stringify(callback),
      });
    }).then(async (payment) => {
      if (!payment) return;
      setPaymentMessage(
        payment.status === 'Captured'
          ? 'Payment confirmed. Your order is being prepared.'
          : `Payment status: ${payment.status}. Your order may still need payment.`,
      );
      setPlacedOrder((current) => current
        ? {
            ...current,
            status: payment.status === 'Captured'
              ? 'Paid'
              : ['Failed', 'Cancelled'].includes(payment.status)
                ? 'PaymentFailed'
                : current.status,
          }
        : current);
      sessionStorage.removeItem('marketmate-pending-payment-order');
      const customerForHistory = getOrCreateGuestCustomerId();
      try {
        const latestOrders = await apiRequest<OrderSummary[]>(
          `/api/v1/orders?customerId=${customerForHistory}`,
        );
        setOrders(latestOrders);
        setPlacedOrder(latestOrders.find((order) => order.orderId === payment.orderId) ?? null);
      } catch (error) {
        setOrderHistoryError(error instanceof Error ? error.message : 'Payment was verified, but order history could not be refreshed.');
      }
      setCheckoutStep('confirmation');
    }).catch((error: unknown) => {
      setPaymentMessage(error instanceof Error
        ? `We could not verify the payment yet: ${error.message}`
        : 'We could not verify the payment yet. Check your order history before trying again.');
    });
  }, []);

  useEffect(() => {
    if (!selectedProduct) return;

    const previousTitle = document.title;
    const descriptionMeta = document.querySelector<HTMLMetaElement>('meta[name="description"]');
    const previousDescription = descriptionMeta?.content;
    document.title = selectedProduct.seoTitle?.trim() || `${selectedProduct.name} | MarketMate`;
    if (descriptionMeta && selectedProduct.seoDescription) {
      descriptionMeta.content = selectedProduct.seoDescription;
    }

    return () => {
      document.title = previousTitle;
      if (descriptionMeta && previousDescription !== undefined) {
        descriptionMeta.content = previousDescription;
      }
    };
  }, [selectedProduct]);

  useEffect(() => {
    if (!hasAuthToken()) return;

    void (async () => {
      try {
        const user = await apiRequest<AuthUser>('/api/v1/auth/me');
        setLoggedInUser(user);
        setProfileForm({ firstName: user.firstName, lastName: user.lastName });
        setDeliveryForm((current) => ({ ...current, email: user.email }));
        try {
          const mergedCart = await apiRequest<CartSummary>('/api/v1/cart/merge', {
            method: 'POST',
            body: JSON.stringify({ guestCustomerId: customerId }),
          });
          setCart(mergedCart);
          setOrders(await apiRequest<OrderSummary[]>(`/api/v1/orders?customerId=${user.id}`));
        } catch {
          setAuthMessage('Signed in, but the guest bag could not be merged. Please refresh and try again.');
        }
        if (user.role === 'Customer') {
          try {
            const mergedWishlist = await apiRequest<WishlistMergeResponse>('/api/v1/wishlist/merge', {
              method: 'POST',
              body: JSON.stringify({ productIds: readWishlist() }),
            });
            setSavedProducts(mapWishlistItems(mergedWishlist.items));
            setWishlist(mergedWishlist.items.map((item) => item.productId));
            localStorage.setItem('marketmate-wishlist', JSON.stringify([]));
            if (mergedWishlist.unavailableProductIds.length > 0) {
              setAuthMessage('Some saved products are no longer available and were not added to your account wishlist.');
            }
          } catch {
            setAuthMessage('Your guest wishlist could not be merged. Please refresh and try again.');
          }
        }
      } catch {
        clearAuthToken();
      }
    })();
  }, [customerId]);

  const loadProducts = useCallback(async (term = searchTerm, nextSortBy = sortBy, nextPage = page) => {
    try {
      const filters: CatalogFilters = {
        ...(minimumPrice !== '' ? { minPrice: Number(minimumPrice) } :
          priceFilter === '100-300' ? { minPrice: 100 } :
            priceFilter === 'over-300' ? { minPrice: 300.01 } : {}),
        ...(maximumPrice !== '' ? { maxPrice: Number(maximumPrice) } :
          priceFilter === 'under-100' ? { maxPrice: 99.99 } :
            priceFilter === '100-300' ? { maxPrice: 300 } : {}),
        ...(selectedBrand ? { brand: selectedBrand } : {}),
        ...(minimumRating ? { minRating: Number(minimumRating) } : {}),
        ...(minimumDiscount ? { minDiscount: Number(minimumDiscount) } : {}),
        ...(selectedCategoryId ? { categoryId: selectedCategoryId } : {}),
        inStockOnly,
      };
      const catalog = await searchProducts(term, nextSortBy, nextPage, 12, filters);
      setProducts(catalog);
      setCatalogError(null);
      setSavedProducts((current) => ({
        ...current,
        ...Object.fromEntries(catalog.filter((product) => wishlist.includes(product.id)).map((product) => [
          product.id,
          { ...product, isAvailable: true },
        ])),
      }));
    } catch (error) {
      setProducts(fallbackProducts);
      setCatalogError(error instanceof Error
        ? error.message
        : 'Unable to load products with these filters. Check the price range and try again.');
      setSavedProducts((current) => ({
        ...current,
        ...Object.fromEntries(fallbackProducts.filter((product) => wishlist.includes(product.id)).map((product) => [
          product.id,
          { ...product, isAvailable: true },
        ])),
      }));
    }
  }, [inStockOnly, maximumPrice, minimumDiscount, minimumPrice, minimumRating, page, priceFilter, searchTerm, selectedBrand, selectedCategoryId, sortBy, wishlist]);

  const activeCustomerId = loggedInUser?.id ?? customerId;

  const loadCart = useCallback(async () => {
    try {
      const cartData = await apiRequest<CartSummary>(`/api/v1/cart?customerId=${activeCustomerId}`);
      setCart(cartData);
    } catch {
      setCart({ customerId: activeCustomerId, items: [], totalAmount: 0, currency: 'USD' });
    }
  }, [activeCustomerId]);

  const loadOrderHistory = useCallback(async () => {
    try {
      const response = await apiRequest<OrderSummary[]>(
        `/api/v1/orders?customerId=${activeCustomerId}`,
      );
      setOrders(response);
      setOrderHistoryError(null);
    } catch (error) {
      setOrderHistoryError(error instanceof Error ? error.message : 'Unable to load order history.');
    }
  }, [activeCustomerId]);

  const loadReturnRequests = useCallback(async () => {
    if (loggedInUser?.role !== 'Customer') {
      setReturnRequests([]);
      return;
    }

    try {
      const requests = await apiRequest<CustomerReturnRequest[]>('/api/v1/returns');
      setReturnRequests(requests);
      setReturnError(null);
    } catch (error) {
      setReturnError(error instanceof Error ? error.message : 'Unable to load return requests.');
    }
  }, [loggedInUser]);

  const submitReturnRequest = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!returnItemForm || !returnReason.trim()) {
      setReturnError('Provide a return reason.');
      return;
    }

    const quantity = Number(returnQuantity);
    if (!Number.isInteger(quantity) || quantity < 1 || quantity > returnItemForm.maxQuantity) {
      setReturnError(`Choose a quantity between 1 and ${returnItemForm.maxQuantity}.`);
      return;
    }

    setIsSubmittingReturn(true);
    setReturnError(null);
    setReturnMessage(null);
    try {
      const created = await apiRequest<CustomerReturnRequest>('/api/v1/returns', {
        method: 'POST',
        body: JSON.stringify({
          orderId: returnItemForm.orderId,
          reason: returnReason.trim(),
          items: [{ orderItemId: returnItemForm.orderItemId, quantity }],
        }),
      });
      setReturnRequests((current) => [created, ...current]);
      setReturnMessage(`Return ${created.id.slice(0, 8)} submitted for ${returnItemForm.productName}.`);
      setReturnReason('');
      setReturnQuantity('1');
      setReturnItemForm(null);
    } catch (error) {
      setReturnError(error instanceof Error ? error.message : 'Unable to submit the return request.');
    } finally {
      setIsSubmittingReturn(false);
    }
  };

  const loadCustomerAddresses = useCallback(async () => {
    if (!loggedInUser || loggedInUser.role !== 'Customer') {
      setCustomerAddresses([]);
      setSelectedAddressId('');
      return;
    }

    if (authMode === 'resend') {
      const response = await apiRequest<{ message: string }>('/api/v1/auth/resend-verification', {
        method: 'POST',
        body: JSON.stringify({ email: form.email }),
      });
      setAuthMode('login');
      setAuthMessage(response.message);
      return;
    }

    try {
      const addresses = await apiRequest<CustomerAddress[]>('/api/v1/account/addresses');
      setCustomerAddresses(addresses);
      setSelectedAddressId((current) =>
        addresses.some((address) => address.id === current)
          ? current
          : addresses.find((address) => address.isDefault)?.id ?? addresses[0]?.id ?? '',
      );
      setAddressError(null);
    } catch (error) {
      setAddressError(error instanceof Error ? error.message : 'Unable to load saved addresses.');
    }
  }, [authMode, form.email, loggedInUser]);

  useEffect(() => {
    void loadCustomerAddresses();
  }, [loadCustomerAddresses]);

  useEffect(() => {
    void loadReturnRequests();
  }, [loadReturnRequests]);

  const toggleOrderDetails = (orderId: string) => {
    setExpandedOrderIds((current) => current.includes(orderId)
      ? current.filter((id) => id !== orderId)
      : [...current, orderId]);
  };

  const cancelOrder = async (orderId: string) => {
    setCancellingOrderId(orderId);
    setOrderHistoryError(null);
    try {
      const updated = await apiRequest<OrderSummary>(`/api/v1/orders/${orderId}/cancel`, {
        method: 'POST',
      });
      setOrders((current) => current.map((order) => order.orderId === orderId ? updated : order));
    } catch (error) {
      setOrderHistoryError(error instanceof Error ? error.message : 'Unable to cancel this order.');
    } finally {
      setCancellingOrderId(null);
    }
  };

  useEffect(() => {
    void loadProducts(searchTerm, sortBy, page);
    void loadCart();
    void loadOrderHistory();
  }, [loadCart, loadOrderHistory, loadProducts, page, searchTerm, sortBy]);

  useEffect(() => {
    void getCatalogBrands()
      .then((brands) => {
        setCatalogBrands(brands);
        setCatalogFilterError(null);
      })
      .catch((error: unknown) => {
        setCatalogFilterError(error instanceof Error ? error.message : 'Unable to load product brands.');
      });
  }, []);

  const loadAdminProducts = async () => {
    try {
      const response = await apiRequest<ProductSummary[]>('/api/v1/admin/products');
      setAdminProducts(response);
    } catch {
      setAdminProducts([]);
    }
  };

  const loadAdminDashboard = async () => {
    try {
      const response = await apiRequest<AdminDashboard>('/api/v1/admin/dashboard');
      setAdminDashboard(response);
      setAdminDashboardError(null);
    } catch (error) {
      setAdminDashboardError(error instanceof Error ? error.message : 'Unable to load dashboard metrics.');
    }
  };

  const loadAdminReport = async () => {
    if (!adminReportFrom || !adminReportTo) {
      setAdminReportError('Choose both a start and end date for the report.');
      return;
    }

    try {
      const query = new URLSearchParams({ from: adminReportFrom, to: adminReportTo });
      setAdminReport(await apiRequest<AdminReport>(`/api/v1/admin/reports?${query.toString()}`));
      setAdminReportError(null);
    } catch (error) {
      setAdminReportError(error instanceof Error ? error.message : 'Unable to load the sales report.');
    }
  };

  const downloadAdminReport = async (type: 'orders' | 'products' | 'categories') => {
    if (!adminReportFrom || !adminReportTo) {
      setAdminReportError('Choose both a start and end date before exporting.');
      return;
    }

    try {
      const query = new URLSearchParams({ type, from: adminReportFrom, to: adminReportTo });
      const blob = await apiDownload(`/api/v1/admin/reports/export?${query.toString()}`);
      const objectUrl = URL.createObjectURL(blob);
      const anchor = document.createElement('a');
      anchor.href = objectUrl;
      anchor.download = `marketmate-${type}-${adminReportFrom}-${adminReportTo}.csv`;
      anchor.click();
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
      setAdminReportError(null);
    } catch (error) {
      setAdminReportError(error instanceof Error ? error.message : 'Unable to download the report.');
    }
  };

  const loadAdminContentPages = async () => {
    try {
      setAdminContentPages(await apiRequest<AdminContentPage[]>('/api/v1/admin/content/pages'));
      setAdminContentError(null);
    } catch (error) {
      setAdminContentError(error instanceof Error ? error.message : 'Unable to load storefront content.');
    }
  };

  const editAdminContentPage = async (page: AdminContentPage) => {
    setEditingContentPageId(page.id);
    setContentForm({
      slug: page.slug,
      title: page.title,
      summary: page.summary,
      text: page.blocks.filter((block) => block.type === 'Text').map((block) => block.text).join('\n\n'),
      imageUrl: page.blocks.find((block) => block.type === 'Image')?.imageUrl ?? '',
      linkUrl: page.blocks.find((block) => block.type === 'Link')?.linkUrl ?? '',
      status: page.status,
      scheduledAtUtc: page.scheduledAtUtc ? toLocalDateTimeInput(page.scheduledAtUtc) : '',
      changeReason: '',
    });
    setContentPagePreview(false);
    try {
      setAdminContentHistory(await apiRequest<ContentPageVersion[]>(`/api/v1/admin/content/pages/${page.id}/history`));
    } catch (error) {
      setAdminContentError(error instanceof Error ? error.message : 'Unable to load content history.');
    }
  };

  const saveAdminContentPage = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const blocks: ContentBlock[] = [{ type: 'Text', text: contentForm.text }];
    const existingLinks = editingContentPageId
      ? adminContentPages.find((page) => page.id === editingContentPageId)?.blocks
          .filter((block) => block.type === 'Link' && !contentForm.linkUrl.trim()) ?? []
      : [];
    blocks.push(...existingLinks);
    if (contentForm.imageUrl.trim()) {
      blocks.push({ type: 'Image', text: contentForm.title, imageUrl: contentForm.imageUrl.trim() });
    }
    if (contentForm.linkUrl.trim()) {
      blocks.push({ type: 'Link', text: contentForm.title, linkUrl: contentForm.linkUrl.trim() });
    }

    try {
      const request = {
        slug: contentForm.slug,
        title: contentForm.title,
        summary: contentForm.summary,
        blocks,
        status: contentForm.status,
        scheduledAtUtc: contentForm.status === 'Scheduled' && contentForm.scheduledAtUtc
          ? new Date(contentForm.scheduledAtUtc).toISOString()
          : null,
        changeReason: contentForm.changeReason,
      };
      const path = editingContentPageId
        ? `/api/v1/admin/content/pages/${editingContentPageId}`
        : '/api/v1/admin/content/pages';
      const result = await apiRequest<AdminContentPage>(path, {
        method: editingContentPageId ? 'PUT' : 'POST',
        body: JSON.stringify(request),
      });
      setAdminContentMessage(`Saved "${result.title}" as ${result.status}.`);
      setAdminContentError(null);
      setEditingContentPageId(result.id);
      await loadAdminContentPages();
      await editAdminContentPage(result);
    } catch (error) {
      setAdminContentError(error instanceof Error ? error.message : 'Unable to save storefront content.');
    }
  };

  const rollbackAdminContentPage = async (version: number) => {
    if (!editingContentPageId) return;

    try {
      const page = await apiRequest<AdminContentPage>(
        `/api/v1/admin/content/pages/${editingContentPageId}/rollback/${version}`,
        { method: 'POST', body: JSON.stringify({ reason: `Admin restored version ${version}.` }) },
      );
      setAdminContentMessage(`Restored version ${version} of "${page.title}".`);
      await loadAdminContentPages();
      await editAdminContentPage(page);
    } catch (error) {
      setAdminContentError(error instanceof Error ? error.message : 'Unable to restore that content version.');
    }
  };

  const loadCustomerSupportTickets = async () => {
    if (!loggedInUser || loggedInUser.role !== 'Customer') return;

    try {
      setCustomerSupportTickets(await apiRequest<SupportTicket[]>('/api/v1/support/tickets'));
      setCustomerSupportError(null);
    } catch (error) {
      setCustomerSupportError(error instanceof Error ? error.message : 'Unable to load support tickets.');
    }
  };

  const createCustomerSupportTicket = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    try {
      const ticket = await apiRequest<SupportTicket>('/api/v1/support/tickets', {
        method: 'POST',
        body: JSON.stringify({
          subject: supportTicketForm.subject,
          orderId: supportTicketForm.orderId || null,
          message: supportTicketForm.body,
        }),
      });
      setSupportTicketForm({ subject: '', orderId: '', body: '' });
      setCustomerSupportMessage(`Support ticket ${ticket.ticketNumber} was created.`);
      await loadCustomerSupportTickets();
    } catch (error) {
      setCustomerSupportError(error instanceof Error ? error.message : 'Unable to create your support ticket.');
    }
  };

  const replyToCustomerSupportTicket = async (ticketId: string) => {
    const body = supportReplyForms[ticketId]?.trim();
    if (!body) return;

    try {
      await apiRequest<SupportTicket>(`/api/v1/support/tickets/${ticketId}/messages`, {
        method: 'POST',
        body: JSON.stringify({ body }),
      });
      setSupportReplyForms((current) => ({ ...current, [ticketId]: '' }));
      setCustomerSupportMessage('Your reply was added to the ticket.');
      await loadCustomerSupportTickets();
    } catch (error) {
      setCustomerSupportError(error instanceof Error ? error.message : 'Unable to send your support reply.');
    }
  };

  const loadAdminSupportTickets = async () => {
    try {
      const query = new URLSearchParams({ page: '1', pageSize: '50' });
      if (adminSupportQuery.trim()) query.set('query', adminSupportQuery.trim());
      if (adminSupportStatus) query.set('status', adminSupportStatus);
      setAdminSupportTickets(await apiRequest<SupportTicket[]>(`/api/v1/admin/support/tickets?${query.toString()}`));
      setAdminSupportError(null);
    } catch (error) {
      setAdminSupportError(error instanceof Error ? error.message : 'Unable to load support tickets.');
    }
  };

  const searchAdminSupportOrders = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    try {
      const query = new URLSearchParams({
        query: adminSupportOrderQuery.trim(),
        page: '1',
        pageSize: '25',
      });
      setAdminSupportOrderResults(
        await apiRequest<typeof adminSupportOrderResults>(`/api/v1/admin/support/orders?${query.toString()}`),
      );
      setAdminSupportError(null);
    } catch (error) {
      setAdminSupportError(error instanceof Error ? error.message : 'Unable to search orders.');
    }
  };

  const updateAdminSupportTicket = async (
    ticket: SupportTicket,
    updates: { status?: string; priority?: string; assignedToId?: string | null; escalate?: boolean },
  ) => {
    try {
      const updated = await apiRequest<SupportTicket>(`/api/v1/admin/support/tickets/${ticket.id}`, {
        method: 'PATCH',
        body: JSON.stringify({
          assignedToId: updates.assignedToId === undefined ? ticket.assignedToId : updates.assignedToId,
          status: updates.status ?? null,
          priority: updates.priority ?? null,
          escalate: updates.escalate ?? false,
        }),
      });
      setAdminSupportTickets((current) => current.map((item) => item.id === updated.id ? updated : item));
      setAdminSupportMessage(`Updated ${updated.ticketNumber}.`);
      setAdminSupportError(null);
    } catch (error) {
      setAdminSupportError(error instanceof Error ? error.message : 'Unable to update the support ticket.');
    }
  };

  const replyAsSupportAgent = async () => {
    if (!selectedAdminSupportTicketId || !adminSupportReply.trim()) return;
    try {
      const updated = await apiRequest<SupportTicket>(
        `/api/v1/admin/support/tickets/${selectedAdminSupportTicketId}/messages`,
        {
          method: 'POST',
          body: JSON.stringify({ body: adminSupportReply, isInternal: adminSupportInternalNote }),
        },
      );
      setAdminSupportReply('');
      setAdminSupportMessage(adminSupportInternalNote ? 'Internal note added.' : 'Customer reply sent.');
      setAdminSupportTickets((current) => current.map((item) => item.id === updated.id ? updated : item));
      setAdminSupportError(null);
    } catch (error) {
      setAdminSupportError(error instanceof Error ? error.message : 'Unable to post the support message.');
    }
  };

  const loadAdminLowStock = async () => {
    try {
      const response = await apiRequest<AdminInventoryStock[]>(
        '/api/v1/admin/inventory/low-stock?threshold=5&limit=100',
      );
      setAdminLowStock(response);
      setAdminInventoryError(null);
    } catch (error) {
      setAdminInventoryError(error instanceof Error ? error.message : 'Unable to load low-stock inventory.');
    }
  };

  const moderateReview = async (review: ProductReview) => {
    try {
      await apiRequest(`/api/v1/admin/reviews/${review.id}/visibility`, {
        method: 'PATCH',
        body: JSON.stringify({
          isVisible: !review.isVisible,
          reason: review.isVisible
            ? 'Admin hid the review after moderation.'
            : 'Admin approved the review after moderation.',
        }),
      });
      await loadAdminDashboard();
      setAuthMessage(review.isVisible ? 'Review hidden from customers.' : 'Review published for customers.');
    } catch (error) {
      setAdminDashboardError(error instanceof Error ? error.message : 'Unable to update review visibility.');
    }
  };

  const loadAdminOrders = async () => {
    try {
      const response = await apiRequest<OrderSummary[]>('/api/v1/admin/orders');
      setAdminOrders(response);
    } catch {
      setAdminOrders([]);
    }
  };

  const loadAdminPayments = async () => {
    try {
      const response = await apiRequest<AdminPayment[]>('/api/v1/admin/payments');
      setAdminPayments(response);
      setAdminPaymentsError(null);
    } catch (error) {
      setAdminPaymentsError(error instanceof Error ? error.message : 'Unable to load payment records.');
    }
  };

  const loadAdminReturns = async () => {
    try {
      const requests = await apiRequest<CustomerReturnRequest[]>('/api/v1/admin/returns?page=1&pageSize=50');
      setAdminReturnRequests(requests);
      setAdminReturnsError(null);
    } catch (error) {
      setAdminReturnsError(error instanceof Error ? error.message : 'Unable to load return requests.');
    }
  };

  const decideAdminReturn = async (request: CustomerReturnRequest, approve: boolean) => {
    try {
      await apiRequest(`/api/v1/admin/returns/${request.id}/decision`, {
        method: 'PATCH',
        body: JSON.stringify({
          approve,
          note: approve ? 'Approved after Admin eligibility review.' : 'Rejected after Admin eligibility review.',
        }),
      });
      await loadAdminReturns();
    } catch (error) {
      setAdminReturnsError(error instanceof Error ? error.message : 'Unable to update the return decision.');
    }
  };

  const inspectAdminReturn = async (request: CustomerReturnRequest) => {
    try {
      await apiRequest(`/api/v1/admin/returns/${request.id}/inspection`, {
        method: 'POST',
        body: JSON.stringify({
          note: 'Items inspected by the fulfillment team.',
          items: request.items.map((item) => ({
            returnItemId: item.returnItemId,
            condition: item.inspectionCondition || 'Inspected',
            restock: returnRestockSelection[item.returnItemId] ?? false,
          })),
        }),
      });
      await loadAdminReturns();
    } catch (error) {
      setAdminReturnsError(error instanceof Error ? error.message : 'Unable to record return inspection.');
    }
  };

  const refundAdminReturn = async (request: CustomerReturnRequest) => {
    try {
      await apiRequest(`/api/v1/admin/returns/${request.id}/refund`, { method: 'POST' });
      await loadAdminReturns();
      await loadAdminPayments();
    } catch (error) {
      setAdminReturnsError(error instanceof Error ? error.message : 'Unable to initiate the return refund.');
    }
  };

  const loadAdminNotifications = async () => {
    try {
      const [templates, logs] = await Promise.all([
        apiRequest<AdminNotificationTemplate[]>('/api/v1/admin/notifications/templates'),
        apiRequest<AdminNotificationLog[]>('/api/v1/admin/notifications/delivery-logs?page=1&pageSize=25'),
      ]);
      setAdminNotificationTemplates(templates);
      setAdminNotificationLogs(logs);
      setAdminNotificationsError(null);
    } catch (error) {
      setAdminNotificationsError(error instanceof Error ? error.message : 'Unable to load notification settings.');
    }
  };

  const updateAdminNotificationTemplate = async (template: AdminNotificationTemplate) => {
    try {
      await apiRequest(`/api/v1/admin/notifications/templates/${encodeURIComponent(template.key)}`, {
        method: 'PUT',
        body: JSON.stringify({
          subjectTemplate: template.subjectTemplate,
          bodyTemplate: template.bodyTemplate,
          isEnabled: template.isEnabled,
        }),
      });
      setAdminNotificationsMessage(`Saved ${template.key} template.`);
      await loadAdminNotifications();
    } catch (error) {
      setAdminNotificationsError(error instanceof Error ? error.message : `Unable to save ${template.key} template.`);
    }
  };

  const retryAdminNotification = async (jobId: string) => {
    try {
      await apiRequest(`/api/v1/admin/notifications/jobs/${jobId}/retry`, { method: 'POST' });
      setAdminNotificationsMessage('Notification queued for retry.');
      await loadAdminNotifications();
    } catch (error) {
      setAdminNotificationsError(error instanceof Error ? error.message : 'Unable to retry notification.');
    }
  };

  const submitAdminRefund = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!refundForm.paymentId) return;

    setSubmittingRefundId(refundForm.paymentId);
    setAdminPaymentsError(null);
    setAdminPaymentsMessage(null);
    try {
      const result = await apiRequest<{ payment: AdminPayment; requiresReview: boolean }>(
        `/api/v1/admin/payments/${refundForm.paymentId}/refund`,
        {
          method: 'POST',
          body: JSON.stringify({
            amount: Number(refundForm.amount),
            reason: refundForm.reason.trim(),
          }),
        },
      );
      setAdminPayments((current) => current.map((payment) =>
        payment.paymentId === result.payment.paymentId ? result.payment : payment));
      setRefundForm({ paymentId: '', amount: '', reason: '' });
      setAdminPaymentsMessage(result.requiresReview
        ? 'Refund submitted; provider confirmation is pending review.'
        : 'Refund request processed.');
      await loadAdminOrders();
      await loadAdminAuditLogs();
    } catch (error) {
      setAdminPaymentsError(error instanceof Error ? error.message : 'Unable to request this refund.');
    } finally {
      setSubmittingRefundId(null);
    }
  };

  const reconcileAdminPayments = async () => {
    setIsReconcilingPayments(true);
    setAdminPaymentsError(null);
    setAdminPaymentsMessage(null);
    try {
      const result = await apiRequest<{
        status: string;
        paymentsChecked: number;
        paymentsUpdated: number;
        mismatchesFound: number;
        summary?: string | null;
      }>('/api/v1/admin/payments/reconciliation', { method: 'POST' });
      setAdminPaymentsMessage(
        result.summary ?? `Reconciliation ${result.status}: ${result.paymentsChecked} checked, ${result.mismatchesFound} mismatches.`,
      );
      await Promise.all([loadAdminPayments(), loadAdminOrders()]);
    } catch (error) {
      setAdminPaymentsError(error instanceof Error ? error.message : 'Payment reconciliation failed.');
    } finally {
      setIsReconcilingPayments(false);
    }
  };

  const loadAdminPricingRules = async () => {
    try {
      const [promotions, taxRules, shippingOptions] = await Promise.all([
        apiRequest<AdminPromotion[]>('/api/v1/admin/promotions'),
        apiRequest<AdminTaxRule[]>('/api/v1/admin/tax-rules'),
        apiRequest<AdminShippingOption[]>('/api/v1/admin/shipping-options'),
      ]);
      setAdminPromotions(promotions);
      setAdminTaxRules(taxRules);
      setAdminShippingOptions(shippingOptions);
      setPricingAdminError(null);
    } catch (error) {
      setPricingAdminError(error instanceof Error ? error.message : 'Unable to load pricing rules.');
    }
  };

  const createPromotion = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setPricingAdminError(null);
    setPricingAdminMessage(null);
    try {
      const startsAtUtc = new Date();
      await apiRequest<AdminPromotion>('/api/v1/admin/promotions', {
        method: 'POST',
        body: JSON.stringify({
          code: promotionForm.code.trim().toUpperCase(),
          discountType: promotionForm.discountType,
          discountValue: promotionForm.discountValue,
          minimumSubtotal: promotionForm.minimumSubtotal,
          currency: promotionForm.currency.toUpperCase(),
          maximumRedemptions: promotionForm.maximumRedemptions
            ? Number(promotionForm.maximumRedemptions)
            : null,
          maximumRedemptionsPerCustomer: promotionForm.maximumRedemptionsPerCustomer,
          startsAtUtc: startsAtUtc.toISOString(),
          endsAtUtc: new Date(startsAtUtc.getTime() + promotionForm.durationDays * 86_400_000).toISOString(),
          isActive: true,
        }),
      });
      setPromotionForm((current) => ({ ...current, code: '' }));
      setPricingAdminMessage('Coupon promotion created.');
      await loadAdminPricingRules();
      await loadAdminAuditLogs();
    } catch (error) {
      setPricingAdminError(error instanceof Error ? error.message : 'Unable to create coupon promotion.');
    }
  };

  const createTaxRule = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setPricingAdminError(null);
    setPricingAdminMessage(null);
    try {
      await apiRequest<AdminTaxRule>('/api/v1/admin/tax-rules', {
        method: 'POST',
        body: JSON.stringify({
          countryCode: taxRuleForm.countryCode.toUpperCase(),
          currency: taxRuleForm.currency.toUpperCase(),
          taxRatePercentage: taxRuleForm.taxRatePercentage,
          shippingFee: taxRuleForm.shippingFee,
          estimatedDeliveryDays: taxRuleForm.estimatedDeliveryDays,
          isActive: true,
        }),
      });
      setPricingAdminMessage('Tax and shipping rule created.');
      await loadAdminPricingRules();
      await loadAdminAuditLogs();
    } catch (error) {
      setPricingAdminError(error instanceof Error ? error.message : 'Unable to create tax and shipping rule.');
    }
  };

  const createShippingOption = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setPricingAdminError(null);
    setPricingAdminMessage(null);
    try {
      await apiRequest<AdminShippingOption>('/api/v1/admin/shipping-options', {
        method: 'POST',
        body: JSON.stringify({
          ...shippingOptionForm,
          countryCode: shippingOptionForm.countryCode.toUpperCase(),
          currency: shippingOptionForm.currency.toUpperCase(),
          isActive: true,
        }),
      });
      setShippingOptionForm((current) => ({ ...current, name: '' }));
      setPricingAdminMessage('Shipping option created.');
      await loadAdminPricingRules();
      await loadAdminAuditLogs();
    } catch (error) {
      setPricingAdminError(error instanceof Error ? error.message : 'Unable to create shipping option.');
    }
  };

  const updateShippingOption = async (
    event: FormEvent<HTMLFormElement>,
    option: AdminShippingOption,
  ) => {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    setPricingAdminError(null);
    setPricingAdminMessage(null);
    try {
      await apiRequest<AdminShippingOption>(`/api/v1/admin/shipping-options/${option.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          countryCode: String(values.get('countryCode')).toUpperCase(),
          currency: String(values.get('currency')).toUpperCase(),
          name: String(values.get('name')).trim(),
          fee: Number(values.get('fee')),
          estimatedDeliveryDays: Number(values.get('estimatedDeliveryDays')),
          isActive: values.get('isActive') === 'on',
        }),
      });
      setPricingAdminMessage(`${option.name} shipping option updated.`);
      await loadAdminPricingRules();
      await loadAdminAuditLogs();
    } catch (error) {
      setPricingAdminError(error instanceof Error ? error.message : 'Unable to update shipping option.');
    }
  };

  const deactivatePricingRule = async (
    kind: 'promotions' | 'tax-rules' | 'shipping-options',
    rule: AdminPromotion | AdminTaxRule | AdminShippingOption,
  ) => {
    setPricingAdminError(null);
    setPricingAdminMessage(null);
    try {
      await apiRequest<void>(`/api/v1/admin/${kind}/${rule.id}`, { method: 'DELETE' });
      setPricingAdminMessage(
        kind === 'promotions'
          ? 'Coupon deactivated.'
          : kind === 'tax-rules'
            ? 'Tax rule deactivated.'
            : 'Shipping option deactivated.',
      );
      await loadAdminPricingRules();
      await loadAdminAuditLogs();
    } catch (error) {
      setPricingAdminError(error instanceof Error ? error.message : 'Unable to deactivate this pricing rule.');
    }
  };

  const saveShipmentFulfillment = async (
    event: FormEvent<HTMLFormElement>,
    order: OrderSummary,
    shipment: OrderShipment,
  ) => {
    event.preventDefault();
    const values = adminFulfillmentForms[shipment.shipmentId] ?? {
      status: ['Paid', 'Confirmed'].includes(order.status) &&
        ['PendingPayment', 'Confirmed'].includes(shipment.status)
        ? 'Processing'
        : shipment.status,
      carrierName: shipment.carrierName ?? '',
      trackingNumber: shipment.trackingNumber ?? '',
      trackingUrl: shipment.trackingUrl ?? '',
      labelUrl: shipment.labelUrl ?? '',
      estimatedDeliveryDate: shipment.estimatedDeliveryAtUtc?.slice(0, 10) ?? '',
      description: '',
      location: '',
    };
    setSavingShipmentId(shipment.shipmentId);
    try {
      const updated = await apiRequest<OrderSummary>(
        `/api/v1/admin/orders/${order.orderId}/shipments/${shipment.shipmentId}`,
        {
        method: 'PATCH',
        body: JSON.stringify({
          status: values.status,
          carrierName: values.carrierName.trim(),
          trackingNumber: values.trackingNumber.trim(),
          trackingUrl: values.trackingUrl.trim(),
          labelUrl: values.labelUrl.trim(),
          estimatedDeliveryAtUtc: values.estimatedDeliveryDate
            ? `${values.estimatedDeliveryDate}T12:00:00.000Z`
            : null,
          description: values.description.trim() || null,
          location: values.location.trim() || null,
        }),
        },
      );
      setAdminOrders((current) => current.map((item) => item.orderId === order.orderId ? updated : item));
      setOrders((current) => current.map((item) => item.orderId === order.orderId ? updated : item));
      setPlacedOrder((current) => current?.orderId === order.orderId ? updated : current);
      setAuthMessage(`Shipment from ${shipment.sellerName} for ${order.orderNumber} updated.`);
      await loadAdminAuditLogs();
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to update order fulfillment.');
    } finally {
      setSavingShipmentId(null);
    }
  };

  const splitShipmentItem = async (
    order: OrderSummary,
    shipment: OrderShipment,
    item: OrderShipment['items'][number],
  ) => {
    setSavingShipmentId(shipment.shipmentId);
    try {
      const updated = await apiRequest<OrderSummary>(
        `/api/v1/admin/orders/${order.orderId}/shipments/${shipment.shipmentId}/split`,
        {
          method: 'POST',
          body: JSON.stringify({ items: [{ orderItemId: item.orderItemId, quantity: 1 }] }),
        },
      );
      setAdminOrders((current) => current.map((currentOrder) =>
        currentOrder.orderId === order.orderId ? updated : currentOrder));
      setOrders((current) => current.map((currentOrder) =>
        currentOrder.orderId === order.orderId ? updated : currentOrder));
      setPlacedOrder((current) => current?.orderId === order.orderId ? updated : current);
      setAuthMessage(`Split one unit of ${item.productName} into a separate shipment.`);
      await loadAdminAuditLogs();
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to split this shipment.');
    } finally {
      setSavingShipmentId(null);
    }
  };

  const loadAdminAuditLogs = async () => {
    try {
      const query = new URLSearchParams({ page: '1', pageSize: '10' });
      for (const [key, value] of Object.entries(adminAuditFilters)) {
        if (!value.trim()) continue;
        if (key === 'from') query.set('fromUtc', `${value}T00:00:00.000Z`);
        else if (key === 'to') {
          const inclusiveEnd = new Date(`${value}T00:00:00.000Z`);
          inclusiveEnd.setUTCDate(inclusiveEnd.getUTCDate() + 1);
          query.set('toUtc', inclusiveEnd.toISOString());
        } else query.set(key, value.trim());
      }
      const response = await apiRequest<{ items: AuditLog[] }>(
        `/api/v1/admin/audit-logs?${query.toString()}`,
      );
      setAdminAuditLogs(response.items);
      setAdminAuditError(null);
    } catch (error) {
      setAdminAuditError(error instanceof Error ? error.message : 'Unable to load audit activity.');
    }
  };

  const loadAdminSecurityEvents = async () => {
    try {
      const query = new URLSearchParams({ page: '1', pageSize: '20' });
      if (adminSecurityEventType.trim()) query.set('eventType', adminSecurityEventType.trim());
      if (adminSecurityDateRange.from) {
        query.set('fromUtc', `${adminSecurityDateRange.from}T00:00:00.000Z`);
      }
      if (adminSecurityDateRange.to) {
        const inclusiveEnd = new Date(`${adminSecurityDateRange.to}T00:00:00.000Z`);
        inclusiveEnd.setUTCDate(inclusiveEnd.getUTCDate() + 1);
        query.set('toUtc', inclusiveEnd.toISOString());
      }
      const response = await apiRequest<{ items: AdminSecurityEvent[] }>(
        `/api/v1/admin/security-events?${query.toString()}`,
      );
      setAdminSecurityEvents(response.items);
      setAdminSecurityError(null);
    } catch (error) {
      setAdminSecurityError(error instanceof Error ? error.message : 'Unable to load security events.');
    }
  };

  const loadAdminBackgroundStatus = async () => {
    try {
      setAdminBackgroundStatus(await apiRequest<BackgroundJobOperationsStatus>(
        '/api/v1/admin/background-jobs/status',
      ));
      setAdminBackgroundError(null);
    } catch (error) {
      setAdminBackgroundError(error instanceof Error ? error.message : 'Unable to load background job status.');
    }
  };

  const downloadAdminSecurityCsv = async (kind: 'audit-logs' | 'security-events') => {
    try {
      const query = new URLSearchParams();
      if (kind === 'security-events' && adminSecurityEventType.trim()) {
        query.set('eventType', adminSecurityEventType.trim());
      }
      const dateRange = kind === 'audit-logs'
        ? { from: adminAuditFilters.from, to: adminAuditFilters.to }
        : adminSecurityDateRange;
      if (kind === 'audit-logs') {
        for (const key of ['action', 'entityType', 'actorEmail', 'entityId'] as const) {
          const value = adminAuditFilters[key].trim();
          if (value) query.set(key, value);
        }
      }
      if (dateRange.from) query.set('fromUtc', `${dateRange.from}T00:00:00.000Z`);
      if (dateRange.to) {
        const inclusiveEnd = new Date(`${dateRange.to}T00:00:00.000Z`);
        inclusiveEnd.setUTCDate(inclusiveEnd.getUTCDate() + 1);
        query.set('toUtc', inclusiveEnd.toISOString());
      }
      const queryString = query.toString();
      const suffix = queryString ? `?${queryString}` : '';
      const blob = await apiDownload(`/api/v1/admin/${kind}/export${suffix}`);
      const objectUrl = URL.createObjectURL(blob);
      const anchor = document.createElement('a');
      anchor.href = objectUrl;
      anchor.download = `marketmate-${kind}-${new Date().toISOString().slice(0, 10)}.csv`;
      anchor.click();
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
      if (kind === 'security-events') setAdminSecurityError(null);
      else setAdminAuditError(null);
    } catch (error) {
      const message = error instanceof Error ? error.message : 'Unable to download the audit export.';
      if (kind === 'security-events') setAdminSecurityError(message);
      else setAdminAuditError(message);
    }
  };

  const addToCart = async (product: ProductSummary, productVariantId?: string) => {
    try {
      const response = await apiRequest<CartSummary>('/api/v1/cart/items', {
        method: 'POST',
        body: JSON.stringify({
          productId: product.id,
          productVariantId: productVariantId || null,
          quantity: 1,
          customerId: loggedInUser?.id ?? customerId,
        }),
      });
      setCart(response);
      const variantName = product.variants?.find(variant => variant.id === productVariantId)?.name;
      setAuthMessage(`Added ${product.name}${variantName ? ` (${variantName})` : ''} to cart.`);
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to add item to cart.');
    }
  };

  const addProductFromCard = async (product: ProductSummary) => {
    if (product.variants?.some(variant => variant.isActive)) {
      await openProductDetails(product);
      return;
    }

    await addToCart(product);
  };

  const handleEmailChangeSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setIsRequestingEmailChange(true);
    setEmailChangeMessage(null);
    try {
      const response = await apiRequest<{ message: string }>('/api/v1/auth/change-email', {
        method: 'POST',
        body: JSON.stringify({ email: emailChange.trim() }),
      });
      setEmailChangeMessage(response.message);
      setEmailChange('');
    } catch (error) {
      setEmailChangeMessage(error instanceof Error ? error.message : 'Unable to request email change.');
    } finally {
      setIsRequestingEmailChange(false);
    }
  };

  const handleProductImageUpload = async (event: FormEvent<HTMLInputElement>, productId: string) => {
    const input = event.currentTarget;
    const files = input.files;
    if (!files?.length) return;

    const formData = new FormData();
    Array.from(files).forEach(file => formData.append('files', file));
    try {
      await apiRequest<ProductImageSummary[]>(`/api/v1/admin/products/${productId}/images`, {
        method: 'POST',
        body: formData,
      });
      await loadAdminProducts();
      await loadProducts();
      setAuthMessage('Product images uploaded.');
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to upload product images.');
    } finally {
      input.value = '';
    }
  };

  const moveProductImage = async (productId: string, image: ProductImageSummary, delta: number) => {
    try {
      await apiRequest(`/api/v1/admin/products/${productId}/images/${image.id}`, {
        method: 'PUT',
        body: JSON.stringify({ sortOrder: image.sortOrder + delta, altText: image.altText }),
      });
      await loadAdminProducts();
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to reorder product images.');
    }
  };

  const updateProductImageAltText = async (
    productId: string,
    image: ProductImageSummary,
    altText: string,
  ) => {
    try {
      await apiRequest(`/api/v1/admin/products/${productId}/images/${image.id}`, {
        method: 'PUT',
        body: JSON.stringify({ sortOrder: image.sortOrder, altText }),
      });
      await loadAdminProducts();
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to update image description.');
    }
  };

  const deleteProductImage = async (productId: string, imageId: string) => {
    try {
      await apiRequest(`/api/v1/admin/products/${productId}/images/${imageId}`, { method: 'DELETE' });
      await loadAdminProducts();
      await loadProducts();
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to delete product image.');
    }
  };

  const adjustVariantInventory = async (productId: string, variant: ProductVariantSummary, delta: number) => {
    try {
      const updated = await apiRequest<ProductVariantSummary>(
        `/api/v1/admin/products/${productId}/variants/${variant.id}/inventory`,
        {
          method: 'POST',
          body: JSON.stringify({ delta, reason: 'Admin inventory adjustment' }),
        },
      );
      setAdminForm(current => ({
        ...current,
        variants: current.variants.map(item =>
          item.id === updated.id ? { ...item, stockQuantity: updated.stockQuantity } : item),
      }));
      await loadAdminProducts();
      await loadAdminLowStock();
      setAuthMessage('Variant inventory updated.');
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to update variant inventory.');
    }
  };

  const updateCartItemQuantity = async (item: CartItem, quantity: number) => {
    if (quantity < 1) {
      await removeCartItem(item);
      return;
    }

    try {
      const response = await apiRequest<CartSummary>(
        `/api/v1/cart/items/${item.id}?quantity=${quantity}`,
        { method: 'PUT' },
      );
      setCart(response);
      setCheckoutMessage(null);
    } catch (error) {
      setCheckoutMessage(error instanceof Error ? error.message : 'Unable to update bag quantity.');
    }
  };

  const removeCartItem = async (item: CartItem) => {
    try {
      const response = await apiRequest<CartSummary>(`/api/v1/cart/items/${item.id}`, {
        method: 'DELETE',
      });
      setCart(response);
      setCheckoutMessage(null);
      if (response.items.length === 0) setCheckoutStep('cart');
    } catch (error) {
      setCheckoutMessage(error instanceof Error ? error.message : 'Unable to remove item from bag.');
    }
  };

  const clearCart = async () => {
    try {
      const response = await apiRequest<CartSummary>(`/api/v1/cart?customerId=${encodeURIComponent(activeCustomerId)}`, {
        method: 'DELETE',
      });
      setCart(response);
      setPricingQuote(null);
      setCouponCode('');
      setCouponMessage(null);
      setCheckoutMessage(null);
      setCheckoutStep('cart');
      setAuthMessage('Your bag has been cleared.');
    } catch (error) {
      setCheckoutMessage(error instanceof Error ? error.message : 'Unable to clear your bag.');
    }
  };

  const loadProductReviews = async (productId: string) => {
    try {
      const summary = await apiRequest<ProductReviewSummary>(`/api/v1/products/${productId}/reviews`);
      setReviews((current) => ({ ...current, [productId]: summary }));
      setReviewError(null);
    } catch (error) {
      setReviewError(error instanceof Error ? error.message : 'Unable to load product reviews.');
    }
  };

  const openProductDetails = async (product: ProductSummary) => {
    try {
      const detail = await getProductByIdOrSlug(product.slug || product.id);
      setSelectedProduct(detail);
      setSelectedProductVariantId(detail.variants?.find(variant => variant.isActive)?.id ?? '');
      setSelectedProductImageIndex(0);
      setReviewError(null);
      setReviewTitle('');
      setReviewText('');
      setRecentlyViewed((current) => {
        const next = [detail, ...current.filter((item) => item.id !== detail.id)].slice(0, 4);
        try {
          localStorage.setItem('marketmate-recently-viewed', JSON.stringify(next));
        } catch {
          // Recently viewed remains available for this session even if storage is unavailable.
        }
        return next;
      });
      void loadProductReviews(detail.id);
    } catch {
      setSelectedProduct({
        ...product,
        sku: 'N/A',
        description: 'Crafted for everyday comfort and a refined workspace.',
        stockQuantity: 0,
        isFeatured: true,
        isActive: true,
        publicationStatus: product.publicationStatus ?? 'Published',
        categoryId: product.categoryId ?? '',
        effectivePrice: getProductEffectivePrice(product),
        discountPercentage: product.discountPercentage ?? 0,
      });
      setSelectedProductVariantId('');
      setSelectedProductImageIndex(0);
      setRecentlyViewed((current) => {
        const next = [product, ...current.filter((item) => item.id !== product.id)].slice(0, 4);
        try {
          localStorage.setItem('marketmate-recently-viewed', JSON.stringify(next));
        } catch {
          // Recently viewed remains available for this session even if storage is unavailable.
        }
        return next;
      });
      setReviewError('Product details could not be loaded. Reviews may be unavailable.');
    }
  };

  const shareProduct = async (product: ProductSummary) => {
    const url = new URL(window.location.href);
    url.searchParams.set('product', product.slug || product.id);
    url.hash = 'catalog';
    const shareData = {
      title: product.name,
      text: `View ${product.name} on MarketMate`,
      url: url.toString(),
    };
    try {
      if (navigator.share) {
        await navigator.share(shareData);
      } else {
        await navigator.clipboard.writeText(url.toString());
        setAuthMessage(`Copied the link for ${product.name}.`);
      }
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') return;
      setAuthMessage(`Could not share ${product.name}.`);
    }
  };

  const itemCount = useMemo(() => cart?.items.reduce((sum, item) => sum + item.quantity, 0) ?? 0, [cart]);

  const visibleProducts = products;
  const searchSuggestions = useMemo(() => {
    const term = searchTerm.trim().toLowerCase();
    if (!term) return [];
    return products
      .filter((product) =>
        product.name.toLowerCase().includes(term)
        || product.brand?.toLowerCase().includes(term)
        || product.categoryId && getProductCategoryName(product.categoryId).toLowerCase().includes(term)
      )
      .slice(0, 5);
  }, [products, searchTerm]);

  const toggleWishlist = async (product: ProductSummary) => {
    if (loggedInUser?.role === 'Customer') {
      try {
        if (wishlist.includes(product.id)) {
          await apiRequest<void>(`/api/v1/wishlist/items/${product.id}`, { method: 'DELETE' });
          setWishlist((current) => current.filter((id) => id !== product.id));
          setSavedProducts((current) => {
            const next = { ...current };
            delete next[product.id];
            return next;
          });
        } else {
          const items = await apiRequest<WishlistApiItem[]>('/api/v1/wishlist/items', {
            method: 'POST',
            body: JSON.stringify({ productId: product.id }),
          });
          const mapped = mapWishlistItems(items);
          setSavedProducts(mapped);
          setWishlist(Object.keys(mapped));
        }
      } catch (error) {
        setAuthMessage(error instanceof Error ? error.message : 'Unable to update your wishlist.');
      }
      return;
    }

    const nextWishlist = wishlist.includes(product.id)
      ? wishlist.filter((id) => id !== product.id)
      : [...wishlist, product.id];
    setWishlist(nextWishlist);
    try {
      localStorage.setItem('marketmate-wishlist', JSON.stringify(nextWishlist));
    } catch {
      setAuthMessage('Wishlist changes could not be saved on this device.');
    }
    setSavedProducts((current) => {
      if (current[product.id]) {
        const next = { ...current };
        delete next[product.id];
        return next;
      }
      return { ...current, [product.id]: { ...product, isAvailable: true } };
    });
  };

  const toggleCompare = (product: ProductSummary) => {
    setCompareList((current) => {
      if (current.some((item) => item.id === product.id)) {
        return current.filter((item) => item.id !== product.id);
      }
      if (current.length >= 3) {
        setCompareNotice('Compare up to 3 products at a time.');
        return current;
      }
      setCompareNotice(null);
      return [...current, product];
    });
  };

  const submitReview = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!selectedProduct || !loggedInUser) {
      setReviewError('Sign in with a customer account to submit a verified-purchase review.');
      return;
    }

    setIsSubmittingReview(true);
    setReviewError(null);
    try {
      await apiRequest<ProductReview>(`/api/v1/products/${selectedProduct.id}/reviews`, {
        method: 'POST',
        body: JSON.stringify({
          rating: reviewRating,
          title: reviewTitle.trim(),
          comment: reviewText.trim(),
        }),
      });
      setReviewTitle('');
      setReviewText('');
      await loadProductReviews(selectedProduct.id);
      setAuthMessage('Thanks! Your verified-purchase review was submitted and is awaiting moderation.');
    } catch (error) {
      setReviewError(error instanceof Error
        ? error.message
        : 'A delivered purchase is required before you can review this product.');
    } finally {
      setIsSubmittingReview(false);
    }
  };

  const refreshPricingQuote = async (requestedShippingOptionId?: string): Promise<boolean> => {
    if (!cart || cart.items.length === 0) {
      setCheckoutMessage('Add at least one item before requesting a price quote.');
      return false;
    }

    const countryCode = loggedInUser?.role === 'Customer'
      ? customerAddresses.find((address) => address.id === selectedAddressId)?.countryCode
      : deliveryForm.countryCode;
    if (!countryCode) {
      setCheckoutMessage('Select a valid delivery address before continuing.');
      return false;
    }

    setIsQuotingPrice(true);
    setCheckoutMessage(null);
    try {
      const availableOptions = await apiRequest<ShippingOption[]>(
        `/api/v1/shipping/options?countryCode=${encodeURIComponent(countryCode)}&currency=${encodeURIComponent(cart.currency)}`,
      );
      setShippingOptions(availableOptions);
      const selectedOption = availableOptions.find((option) =>
        option.id === (requestedShippingOptionId ?? selectedShippingOptionId)) ?? availableOptions[0];
      if (!selectedOption) {
        setPricingQuote(null);
        setSelectedShippingOptionId('');
        setCheckoutMessage(`No delivery methods are available for ${countryCode} and ${cart.currency}.`);
        return false;
      }

      setSelectedShippingOptionId(selectedOption.id);
      const quote = await apiRequest<PricingQuote>('/api/v1/checkout/validate', {
        method: 'POST',
        body: JSON.stringify({
          customerId: activeCustomerId,
          addressId: loggedInUser?.role === 'Customer' ? selectedAddressId : null,
          countryCode,
          couponCode: couponCode.trim() || null,
          shippingOptionId: selectedOption.id,
        }),
      });
      setPricingQuote(quote);
      setCouponMessage(quote.couponCode
        ? `Coupon ${quote.couponCode} applied.`
        : couponCode.trim()
          ? 'Coupon is not valid.'
          : 'Price quote updated.');
      setCheckoutMessage(null);
      return true;
    } catch (error) {
      setPricingQuote(null);
      setCheckoutMessage(error instanceof Error ? error.message : 'Unable to calculate the checkout total.');
      return false;
    } finally {
      setIsQuotingPrice(false);
    }
  };

  const handleReviewCheckout = async () => {
    setTermsAccepted(false);
    if (await refreshPricingQuote()) {
      setCheckoutStep('payment');
    }
  };

  const openAdmin = () => {
    if (loggedInUser?.role === 'Support') {
      setShowSupport(true);
      void loadAdminSupportTickets();
      return;
    }
    if (loggedInUser?.role !== 'Admin') {
      setAuthMessage('Sign in with an Admin account to manage the catalog and orders.');
      if (!loggedInUser) setShowAuth(true);
      return;
    }

    setShowSupport(false);
    const requestedAdminPage = window.location.hash.match(/^#admin\/([a-z-]+)$/)?.[1];
    setAdminPage(requestedAdminPage ?? 'overview');
    setCustomerPage('home');
    setPortalPage(null);
    setShowAdmin(true);
    window.history.pushState(null, '', `#admin/${requestedAdminPage ?? 'overview'}`);
    void loadAdminDashboard();
    void loadAdminLowStock();
    void loadAdminProducts();
    void loadAdminOrders();
    void loadAdminPayments();
    void loadAdminReturns();
    void loadAdminNotifications();
    void loadAdminAuditLogs();
    void loadAdminSecurityEvents();
    void loadAdminBackgroundStatus();
    void loadAdminPricingRules();
    void loadAdminContentPages();
    void loadAdminSupportTickets();
    if (showAdmin) scrollToSection('admin');
  };

  const navigateAdminPage = (pageName: string) => {
    setAdminPage(pageName);
    window.history.pushState(null, '', `#admin/${pageName}`);
  };

  const navigateCustomerPage = (page: CustomerPage) => {
    setShowAdmin(false);
    setCustomerPage(page);
    setPortalPage(page === 'account' || page === 'addresses' ? 'account' : page === 'help' ? 'help' : null);
    window.history.pushState(null, '', page === 'home' ? '#top' : `#customer/${page}`);
    window.scrollTo({ top: 0, behavior: 'auto' });
  };

  const navigateStorefront = (section = 'top') => {
    navigateCustomerPage('home');
    if (section !== 'top') {
      window.history.pushState(null, '', `#${section}`);
      window.setTimeout(() => scrollToSection(section), 0);
    }
  };

  useEffect(() => {
    const syncNavigationRoute = () => {
      const hash = window.location.hash;
      const adminMatch = hash.match(/^#admin\/([a-z-]+)$/);
      if (adminMatch) {
        setCustomerPage('home');
        setPortalPage(null);
        setAdminPage(adminMatch[1]);
        if (loggedInUser?.role === 'Admin') setShowAdmin(true);
        return;
      }

      const customerRoute = getCustomerPageFromHash(hash);
      const nextPage = customerRoute ?? 'home';
      setCustomerPage(nextPage);
      setPortalPage(nextPage === 'account' || nextPage === 'addresses' ? 'account' : nextPage === 'help' ? 'help' : null);
      setShowAdmin(false);
    };
    syncNavigationRoute();
    window.addEventListener('popstate', syncNavigationRoute);
    window.addEventListener('hashchange', syncNavigationRoute);
    return () => {
      window.removeEventListener('popstate', syncNavigationRoute);
      window.removeEventListener('hashchange', syncNavigationRoute);
    };
  }, [loggedInUser?.role]);

  const selectCategory = (search: string) => {
    setSearchTerm(search);
    setPage(1);
    scrollToSection('catalog');
  };

  const handleCheckout = async () => {
    if (!cart || cart.items.length === 0) {
      setCheckoutMessage('Add at least one item to your cart before checking out.');
      return;
    }

    if (!termsAccepted) {
      setCheckoutMessage('Confirm your delivery details and accept the purchase terms before placing the order.');
      return;
    }

    if (loggedInUser?.role === 'Customer' &&
        !customerAddresses.some((address) => address.id === selectedAddressId)) {
      setCheckoutMessage('Select a saved delivery address before continuing.');
      return;
    }

    setIsSubmittingOrder(true);
    setCheckoutMessage(null);
    try {
      const checkoutRequest = {
        customerId: loggedInUser?.id ?? customerId,
        email: deliveryForm.email,
        shippingAddress: [
          customerAddresses.find((address) => address.id === selectedAddressId)?.recipientName ?? deliveryForm.fullName,
          customerAddresses.find((address) => address.id === selectedAddressId)?.line1 ?? deliveryForm.address,
          customerAddresses.find((address) => address.id === selectedAddressId)?.city ?? deliveryForm.city,
          customerAddresses.find((address) => address.id === selectedAddressId)?.postalCode ?? deliveryForm.postalCode,
          customerAddresses.find((address) => address.id === selectedAddressId)?.phone ?? deliveryForm.phone,
        ].filter(Boolean).join(', '),
        ...(loggedInUser?.role === 'Customer' ? { addressId: selectedAddressId } : {}),
        paymentMethod: selectedPaymentMethod,
        countryCode: loggedInUser?.role === 'Customer'
          ? customerAddresses.find((address) => address.id === selectedAddressId)?.countryCode
          : deliveryForm.countryCode,
        couponCode: couponCode.trim() || null,
        shippingOptionId: selectedShippingOptionId,
        termsAccepted,
      };
      const requestBody = JSON.stringify(checkoutRequest);
      const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(requestBody));
      const requestFingerprint = Array.from(new Uint8Array(digest))
        .map((byte) => byte.toString(16).padStart(2, '0'))
        .join('');
      const attemptStorageKey = `marketmate-checkout-attempt:${activeCustomerId}`;
      const storedAttempt = sessionStorage.getItem(attemptStorageKey);
      let attempt: { fingerprint: string; key: string } | null = null;
      if (storedAttempt) {
        try {
          const parsed: unknown = JSON.parse(storedAttempt);
          if (
            parsed &&
            typeof parsed === 'object' &&
            'fingerprint' in parsed &&
            parsed.fingerprint === requestFingerprint &&
            'key' in parsed &&
            typeof parsed.key === 'string'
          ) {
            attempt = { fingerprint: parsed.fingerprint, key: parsed.key };
          }
        } catch {
          sessionStorage.removeItem(attemptStorageKey);
        }
      }
      attempt ??= { fingerprint: requestFingerprint, key: crypto.randomUUID() };
      sessionStorage.setItem(attemptStorageKey, JSON.stringify(attempt));

      const response = await apiRequest<OrderSummary>('/api/v1/orders', {
        method: 'POST',
        headers: { 'Idempotency-Key': attempt.key },
        body: requestBody,
      });

      sessionStorage.removeItem(attemptStorageKey);
      setOrders((current) => [response, ...current]);
      setCart({ customerId, items: [], totalAmount: 0, currency: 'USD' });
      setPricingQuote(null);
      setCouponCode('');
      setTermsAccepted(false);
      setPlacedOrder(response);
      setCheckoutStep('confirmation');
      setPaymentMessage(null);
      void loadOrderHistory();
      if (selectedPaymentMethod === 'online') {
        sessionStorage.setItem('marketmate-pending-payment-order', JSON.stringify(response));
        try {
          const payment = await apiRequest<{ checkoutUrl: string | null }>('/api/v1/payments', {
            method: 'POST',
            body: JSON.stringify({ orderId: response.orderId, customerId: activeCustomerId }),
          });
          if (!payment.checkoutUrl) {
            throw new Error('Razorpay did not return a checkout link.');
          }
          window.location.assign(payment.checkoutUrl);
        } catch (error) {
          setPaymentMessage(
            error instanceof Error
              ? `Your order was placed, but payment could not be started: ${error.message}`
              : 'Your order was placed, but payment could not be started. Retry below.',
          );
        }
      }
    } catch (error) {
      setCheckoutMessage(error instanceof Error ? error.message : 'Unable to complete checkout.');
    } finally {
      setIsSubmittingOrder(false);
    }
  };

  const retryOnlinePayment = async () => {
    if (!placedOrder) return;
    setIsSubmittingOrder(true);
    setPaymentMessage(null);
    try {
      const payment = await apiRequest<{ checkoutUrl: string | null }>('/api/v1/payments', {
        method: 'POST',
        body: JSON.stringify({ orderId: placedOrder.orderId, customerId: activeCustomerId }),
      });
      if (!payment.checkoutUrl) {
        throw new Error('Razorpay did not return a checkout link.');
      }
      sessionStorage.setItem('marketmate-pending-payment-order', JSON.stringify(placedOrder));
      window.location.assign(payment.checkoutUrl);
    } catch (error) {
      setPaymentMessage(error instanceof Error ? error.message : 'Unable to start payment.');
    } finally {
      setIsSubmittingOrder(false);
    }
  };

  const handleProfileSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!loggedInUser) return;

    setIsSavingProfile(true);
    setProfileMessage(null);
    try {
      const updated = await apiRequest<AuthUser>('/api/v1/auth/me', {
        method: 'PATCH',
        body: JSON.stringify({
          email: loggedInUser.email,
          firstName: profileForm.firstName.trim(),
          lastName: profileForm.lastName.trim(),
        }),
      });
      setLoggedInUser(updated);
      setProfileForm({ firstName: updated.firstName, lastName: updated.lastName });
      setProfileMessage('Your account details have been updated.');
    } catch (error) {
      setProfileMessage(error instanceof Error ? error.message : 'Unable to update your account details.');
    } finally {
      setIsSavingProfile(false);
    }
  };

  const handleAddressSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!loggedInUser || loggedInUser.role !== 'Customer') return;

    setIsSavingAddress(true);
    setAddressError(null);
    setAddressMessage(null);
    try {
      const saved = await apiRequest<CustomerAddress>(
        editingAddressId
          ? `/api/v1/account/addresses/${editingAddressId}`
          : '/api/v1/account/addresses',
        {
          method: editingAddressId ? 'PUT' : 'POST',
          body: JSON.stringify({
            ...addressForm,
            ...(customerAddresses.length === 0 ? { isDefault: true } : {}),
          }),
        },
      );
      setAddressMessage(editingAddressId ? 'Delivery address updated.' : 'Delivery address saved.');
      setAddressForm(emptyAddressForm);
      setEditingAddressId(null);
      await loadCustomerAddresses();
      setSelectedAddressId(saved.id);
    } catch (error) {
      setAddressError(error instanceof Error ? error.message : 'Unable to save this address.');
    } finally {
      setIsSavingAddress(false);
    }
  };

  const editAddress = (address: CustomerAddress) => {
    setAddressForm({
      label: address.label,
      recipientName: address.recipientName,
      phone: address.phone,
      line1: address.line1,
      line2: address.line2 ?? '',
      city: address.city,
      stateOrRegion: address.stateOrRegion,
      postalCode: address.postalCode,
      countryCode: address.countryCode,
      currencyPreference: address.currencyPreference,
      isDefault: address.isDefault,
    });
    setEditingAddressId(address.id);
    setAddressMessage(null);
    setAddressError(null);
  };

  const deleteAddress = async (address: CustomerAddress) => {
    setAddressError(null);
    setAddressMessage(null);
    try {
      await apiRequest(`/api/v1/account/addresses/${address.id}`, { method: 'DELETE' });
      setAddressMessage('Delivery address deleted.');
      if (editingAddressId === address.id) {
        setAddressForm(emptyAddressForm);
        setEditingAddressId(null);
      }
      await loadCustomerAddresses();
    } catch (error) {
      setAddressError(error instanceof Error ? error.message : 'Unable to delete this address.');
    }
  };

  const makeDefaultAddress = async (address: CustomerAddress) => {
    setAddressError(null);
    setAddressMessage(null);
    try {
      await apiRequest<CustomerAddress>(`/api/v1/account/addresses/${address.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          label: address.label,
          recipientName: address.recipientName,
          phone: address.phone,
          line1: address.line1,
          line2: address.line2,
          city: address.city,
          stateOrRegion: address.stateOrRegion,
          postalCode: address.postalCode,
          countryCode: address.countryCode,
          currencyPreference: address.currencyPreference,
          isDefault: true,
        }),
      });
      setAddressMessage('Default delivery address updated.');
      await loadCustomerAddresses();
    } catch (error) {
      setAddressError(error instanceof Error ? error.message : 'Unable to update the default address.');
    }
  };

  const handleAdminSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    try {
      const payload = {
        id: adminForm.id || undefined,
        name: adminForm.name,
        brand: adminForm.brand.trim(),
        slug: adminForm.slug || adminForm.name.toLowerCase().replace(/[^a-z0-9]+/g, '-'),
        sku: adminForm.sku.trim() ||
          `${adminForm.name.slice(0, 3).toUpperCase()}-${crypto.randomUUID().slice(0, 8).toUpperCase()}`,
        description: adminForm.description,
        price: Number(adminForm.price),
        discountPercentage: Number(adminForm.discountPercentage),
        cardOffer: adminForm.cardOffer.trim() || null,
        currency: 'USD',
        imageUrl: adminForm.imageUrl,
        sellerName: adminForm.sellerName.trim(),
        sellerContactEmail: adminForm.sellerContactEmail.trim(),
        estimatedDeliveryDays: Number(adminForm.estimatedDeliveryDays),
        stockQuantity: Number(adminForm.stockQuantity),
        isFeatured: adminForm.isFeatured,
        isActive: adminForm.publicationStatus === 'Published',
        publicationStatus: adminForm.publicationStatus,
        seoTitle: adminForm.seoTitle.trim() || null,
        seoDescription: adminForm.seoDescription.trim() || null,
        variants: adminForm.variants.map(variant => ({
          id: variant.id || undefined,
          name: variant.name.trim(),
          sku: variant.sku.trim(),
          price: variant.price === null || Number.isNaN(Number(variant.price)) ? null : Number(variant.price),
          discountPercentage: variant.discountPercentage === null ||
            Number.isNaN(Number(variant.discountPercentage))
            ? null
            : Number(variant.discountPercentage),
          stockQuantity: Number(variant.stockQuantity),
          isActive: variant.isActive,
        })),
        categoryId: adminForm.categoryId,
      };

      if (adminForm.id) {
        await apiRequest('/api/v1/admin/products/' + adminForm.id, {
          method: 'PUT',
          body: JSON.stringify(payload),
        });
      } else {
        await apiRequest('/api/v1/admin/products', {
          method: 'POST',
          body: JSON.stringify(payload),
        });
      }

      setAdminForm(defaultAdminForm);

      await loadAdminProducts();
      await loadAdminLowStock();
      await loadAdminAuditLogs();
      await loadProducts();
      setAuthMessage('Catalog updated successfully.');
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to save catalog item.');
    }
  };

  const handleAdminDelete = async (productId: string) => {
    try {
      await apiRequest(`/api/v1/admin/products/${productId}`, {
        method: 'DELETE',
      });
      await loadAdminProducts();
      await loadAdminAuditLogs();
      await loadProducts();
      setAuthMessage('Product removed from catalog.');
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to delete product.');
    }
  };

  const handleInventoryAdjustment = async (productId: string, delta: number) => {
    try {
      await apiRequest('/api/v1/admin/inventory/adjustments', {
        method: 'POST',
        body: JSON.stringify({ productId, delta, reason: delta >= 0 ? 'Inventory restock' : 'Inventory correction' }),
      });
      await loadAdminProducts();
      await loadAdminAuditLogs();
      await loadAdminLowStock();
      await loadProducts();
      setAuthMessage(delta >= 0 ? 'Inventory increased.' : 'Inventory reduced.');
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to update inventory.');
    }
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    try {
      if (authMode === 'forgot') {
        const response = await apiRequest<{ message: string }>('/api/v1/auth/forgot-password', {
          method: 'POST',
          body: JSON.stringify({ email: form.email }),
        });
        setAuthMode('login');
        setAuthMessage(response.message);
        return;
      }

      if (authMode === 'reset') {
        const response = await apiRequest<{ message: string }>('/api/v1/auth/reset-password', {
          method: 'POST',
          body: JSON.stringify({ token: passwordResetToken, newPassword: form.password }),
        });
        setAuthMode('login');
        setPasswordResetToken(null);
        setForm((current) => ({ ...current, password: '' }));
        setAuthMessage(response.message);
        return;
      }

      const endpoint = authMode === 'login' ? '/api/v1/auth/login' : '/api/v1/auth/register';
      const payload =
        authMode === 'login'
          ? { email: form.email, password: form.password }
          : {
              email: form.email,
              password: form.password,
              firstName: form.firstName,
              lastName: form.lastName,
            };

      const response = await apiRequest<AuthResponse>(endpoint, {
        method: 'POST',
        body: JSON.stringify(payload),
      });

      if (response.emailVerificationRequired || !response.token) {
        setAuthMessage('Account created. Check your email for a verification link before signing in.');
        setForm((current) => ({ ...current, password: '' }));
        return;
      }

      setLoggedInUser(response.user);
      setProfileForm({ firstName: response.user.firstName, lastName: response.user.lastName });
      setDeliveryForm((current) => ({ ...current, email: response.user.email }));
      setAuthToken(response.token);
      let cartMergeFailed = false;
      try {
        const mergedCart = await apiRequest<CartSummary>('/api/v1/cart/merge', {
          method: 'POST',
          body: JSON.stringify({ guestCustomerId: customerId }),
        });
        setCart(mergedCart);
        setOrders(await apiRequest<OrderSummary[]>(`/api/v1/orders?customerId=${response.user.id}`));
      } catch {
        cartMergeFailed = true;
      }
      let wishlistMergeMessage: string | null = null;
      if (response.user.role === 'Customer') {
        try {
          const mergedWishlist = await apiRequest<WishlistMergeResponse>('/api/v1/wishlist/merge', {
            method: 'POST',
            body: JSON.stringify({ productIds: readWishlist() }),
          });
          const mappedWishlist = mapWishlistItems(mergedWishlist.items);
          setSavedProducts(mappedWishlist);
          setWishlist(Object.keys(mappedWishlist));
          localStorage.setItem('marketmate-wishlist', JSON.stringify([]));
          if (mergedWishlist.unavailableProductIds.length > 0) {
            wishlistMergeMessage = ' Some saved products were unavailable and were not added.';
          }
        } catch {
          wishlistMergeMessage = ' Your guest wishlist could not be merged; please retry from Wishlist.';
        }
      }
      setDeliveryForm((current) => ({ ...current, email: response.user.email }));
      const loginMessage = cartMergeFailed
        ? 'Signed in, but the guest bag could not be merged. Please refresh and try again.'
        : authMode === 'login'
          ? `Welcome back, ${response.user.firstName}.`
          : `Account created for ${response.user.firstName}.`;
      setAuthMessage(`${loginMessage}${wishlistMergeMessage ?? ''}`);
      setShowAuth(false);
    } catch (error) {
      setAuthMessage(error instanceof Error ? error.message : 'Unable to process authentication request.');
    }
  };

  const selectedProductVariant = selectedProduct?.variants?.find(
    variant => variant.id === selectedProductVariantId && variant.isActive,
  );
  const selectedProductImages = selectedProduct?.images ?? [];

  return (
    <div
      className={`shop-shell ${showAdmin ? 'admin-mode' : ''} ${customerPage !== 'home' && !showAdmin ? 'customer-mode' : ''}`}
      data-customer-page={customerPage}
      id="top"
    >
      <header className="topbar">
        <a className="brand-block" href="#top" aria-label="MarketMate home" onClick={(event) => { event.preventDefault(); navigateStorefront(); }}>
          <span className="brand-mark">M</span>
          <div className="brand-copy">
            <span className="brand-name">MarketMate</span>
            <span className="brand-tag">Deals every day</span>
          </div>
        </a>

        <form
          className="header-search"
          onSubmit={(event) => {
            event.preventDefault();
            setShowSearchSuggestions(false);
            const term = searchTerm.trim();
            if (term) {
              setSearchHistory((current) => {
                const next = [term, ...current.filter((item) => item.toLowerCase() !== term.toLowerCase())].slice(0, 5);
                try {
                  localStorage.setItem('marketmate-search-history', JSON.stringify(next));
                } catch {
                  // Search history remains available for this session if storage is unavailable.
                }
                return next;
              });
            }
            scrollToSection('catalog');
          }}
        >
          <input
            type="search"
            value={searchTerm}
            onChange={(event) => {
              const nextValue = event.target.value;
              setSearchTerm(nextValue);
              setPage(1);
              setShowSearchSuggestions(nextValue.trim().length > 0);
            }}
            onFocus={() => setShowSearchSuggestions(true)}
            onBlur={() => window.setTimeout(() => setShowSearchSuggestions(false), 120)}
            placeholder="Search for products, brands and more"
            aria-label="Search products"
            aria-expanded={showSearchSuggestions && (searchSuggestions.length > 0 || (!searchTerm.trim() && searchHistory.length > 0))}
            aria-controls="search-suggestions"
          />
          <button type="submit" className="search-button">Search</button>
          {showSearchSuggestions && (searchSuggestions.length > 0 || (!searchTerm.trim() && searchHistory.length > 0)) && (
            <div className="search-suggestions" id="search-suggestions" role="listbox">
              {!searchTerm.trim() && searchHistory.length > 0 && (
                <div className="search-history-heading">
                  <span>Recent searches</span>
                  <button
                    type="button"
                    onMouseDown={(event) => event.preventDefault()}
                    onClick={() => {
                      setSearchHistory([]);
                      try {
                        localStorage.removeItem('marketmate-search-history');
                      } catch {
                        // Clearing session state is sufficient if browser storage is unavailable.
                      }
                    }}
                  >
                    Clear
                  </button>
                </div>
              )}
              {searchSuggestions.map((product) => (
                <button
                  type="button"
                  role="option"
                  key={product.id}
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => {
                    setSearchTerm(product.name);
                    setShowSearchSuggestions(false);
                    setPage(1);
                    void openProductDetails(product);
                  }}
                >
                  <span>{product.name}</span>
                  <small>{product.currency} {getProductEffectivePrice(product).toFixed(2)}</small>
                </button>
              ))}
              {!searchTerm.trim() && searchHistory.map((term) => (
                <button
                  type="button"
                  role="option"
                  key={term}
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => {
                    setSearchTerm(term);
                    setShowSearchSuggestions(false);
                    setPage(1);
                    scrollToSection('catalog');
                  }}
                >
                  <span aria-hidden="true">↶</span>
                  <span>{term}</span>
                </button>
              ))}
            </div>
          )}
        </form>

        <nav className="main-nav" aria-label="Primary navigation">
          <a href="#top" onClick={(event) => { event.preventDefault(); navigateStorefront(); }}>Home</a>
          <a href="#deals" onClick={(event) => { event.preventDefault(); navigateStorefront('deals'); }}>Deals</a>
          <a href="#customer/wishlist" onClick={(event) => { event.preventDefault(); navigateCustomerPage('wishlist'); }}>Wishlist{wishlist.length > 0 ? ` (${wishlist.length})` : ''}</a>
          <a href="#customer/bag" aria-label={`Shopping bag, ${itemCount} items`} onClick={(event) => { event.preventDefault(); navigateCustomerPage('bag'); }}>
            Bag{itemCount > 0 ? ` (${itemCount})` : ''}
          </a>
          <a href="#customer/orders" onClick={(event) => { event.preventDefault(); navigateCustomerPage('orders'); }}>Orders</a>
          <a
            href="#customer/account"
            onClick={(event) => {
              event.preventDefault();
              setProfileMessage(null);
              navigateCustomerPage('account');
            }}
          >
            Account
          </a>
          <a
            href="#customer/help"
            onClick={(event) => {
              event.preventDefault();
              navigateCustomerPage('help');
            }}
          >
            Help
          </a>
          {loggedInUser?.role !== 'Admin' && loggedInUser?.role !== 'Support' && (
            <a href="#customer/support" onClick={(event) => { event.preventDefault(); navigateCustomerPage('support'); }}>
              Support
            </a>
          )}
          {(loggedInUser?.role === 'Admin' || loggedInUser?.role === 'Support') && (
            <a
              href="#admin"
              onClick={(event) => {
                event.preventDefault();
                openAdmin();
              }}
            >
              {loggedInUser.role === 'Admin' ? 'Admin' : 'Support'}
            </a>
          )}
        </nav>

        <button
          type="button"
          className="nav-action"
          onClick={() => {
            if (loggedInUser) {
              if (loggedInUser.role === 'Customer') {
                try {
                  localStorage.setItem('marketmate-wishlist', JSON.stringify(wishlist));
                } catch {
                  setAuthMessage('Your wishlist could not be copied to this device before signing out.');
                }
              }
              void apiRequest('/api/v1/auth/logout', { method: 'POST' }).catch(() => {
                setAuthMessage('Signed out locally, but the server could not revoke the session.');
              });
              clearAuthToken();
              setLoggedInUser(null);
              setCustomerSupportTickets([]);
              setShowAdmin(false);
              setAdminProducts([]);
              setAdminOrders([]);
              void apiRequest<CartSummary>(`/api/v1/cart?customerId=${customerId}`)
                .then(setCart)
                .catch(() => setAuthMessage('Signed out, but the guest bag could not be reloaded.'));
              setAuthMessage('You have been signed out.');
              return;
            }
            setShowAuth(true);
          }}
        >
          {loggedInUser ? 'Sign out' : 'Sign in'}
        </button>
      </header>

      <div className="announcement-bar">
        <span>MarketMate edit</span>
        <span>Good design for the everyday</span>
        <a href="#catalog" onClick={() => { setSearchTerm(''); setPage(1); }}>
          Explore the collection <span aria-hidden="true">→</span>
        </a>
      </div>

      <div className="promo-strip" aria-label="Category menu">
        {categoryPills.map((category) => (
          <button
            key={category.label}
            type="button"
            className={`promo-chip ${searchTerm === category.search ? 'active' : ''}`}
            onClick={() => {
              selectCategory(category.search);
            }}
          >
            {category.label}
          </button>
        ))}
      </div>
      {authMessage && !showAuth && (
        <p className="global-status" role="status">
          {authMessage}
          <button type="button" aria-label="Dismiss notification" onClick={() => setAuthMessage(null)}>×</button>
        </p>
      )}

      <main className="content two-column-layout">
        <section className="content-main">
          <section className="hero">
            <div className="hero-copy">
              <p className="eyebrow">Shop lighting · seating · workspace</p>
              <h1>Thoughtful pieces for everyday living.</h1>
              <p className="subheading">
                Explore lighting, seating, and workspace essentials selected for comfort, function, and lasting style.
              </p>
              <div className="cta-row">
                <button
                  type="button"
                  className="primary"
                  onClick={() => scrollToSection('catalog')}
                >
                  Shop best sellers
                </button>
                {(loggedInUser?.role === 'Admin' || loggedInUser?.role === 'Support') && (
                  <button type="button" className="secondary" onClick={openAdmin}>
                    {loggedInUser.role === 'Admin' ? 'View admin' : 'Support desk'}
                  </button>
                )}
              </div>
              <div className="hero-stats">
                <div>
                  <strong>Search</strong>
                  <span>find your product</span>
                </div>
                <div>
                  <strong>Compare</strong>
                  <span>up to 3 products</span>
                </div>
                <div>
                  <strong>Wishlist</strong>
                  <span>save for later</span>
                </div>
              </div>
            </div>

            <aside className="hero-card" aria-label="Featured deal panel">
              {products[0] && (
                <>
                  <img className="spotlight-image" src={products[0].imageUrl} alt={products[0].name} />
                  <div className="spotlight-shade" />
                  <div className="spotlight-copy">
                    <span className="pill">Featured pick</span>
                    <p className="spotlight-kicker">A little more considered</p>
                    <h2>{products[0].name}</h2>
                    <div className="spotlight-footer">
                      <strong>{products[0].currency} {getProductEffectivePrice(products[0]).toFixed(2)}</strong>
                      <button type="button" onClick={() => void openProductDetails(products[0])}>
                        Explore <span aria-hidden="true">→</span>
                      </button>
                    </div>
                  </div>
                </>
              )}
            </aside>
          </section>

          <section className="service-strip" aria-label="Shopping features">
            <div><span aria-hidden="true">⌕</span><p><strong>Find your fit</strong><small>Search and filter the collection</small></p></div>
            <div><span aria-hidden="true">♡</span><p><strong>Save your picks</strong><small>Keep a wishlist for later</small></p></div>
            <div><span aria-hidden="true">↗</span><p><strong>Shop simply</strong><small>Cart and order flow in one place</small></p></div>
          </section>

          <section className="shop-category-section" aria-labelledby="shop-category-title">
            <div className="section-header category-section-heading">
              <div>
                <p className="eyebrow">Explore the edit</p>
                <h3 id="shop-category-title">Shop by category</h3>
              </div>
              <a href="#catalog">Browse all products <span aria-hidden="true">→</span></a>
            </div>
            <div className="shop-category-grid">
              {shopCategories.map((category) => (
                <button
                  key={category.title}
                  type="button"
                  className={`shop-category-card ${category.tone}`}
                  onClick={() => selectCategory(category.search)}
                >
                  <span className="category-art" aria-hidden="true">{category.icon}</span>
                  <span className="category-card-copy">
                    <strong>{category.title}</strong>
                    <span>{category.subtitle}</span>
                    <span className="category-link">Discover <span aria-hidden="true">→</span></span>
                  </span>
                </button>
              ))}
            </div>
          </section>

          <section className="deal-grid" id="deals" aria-label="Promotional deals">
            {promoDeals.map((deal) => (
              <button
                key={deal.title}
                type="button"
                className={`deal-card ${deal.accent}`}
                onClick={() => selectCategory(deal.search)}
              >
                <p>{deal.title}</p>
                <strong>{deal.subtitle}</strong>
                <span className="deal-card-link">Shop this edit <span aria-hidden="true">→</span></span>
              </button>
            ))}
          </section>

          {showAuth && (
            <div className="auth-backdrop" onMouseDown={(event) => {
              if (event.target === event.currentTarget) setShowAuth(false);
            }}>
              <aside className="auth-panel" aria-label="Authentication panel" role="dialog" aria-modal="true" aria-labelledby="auth-title">
                <div className="auth-panel-heading">
                  <div>
                    <p className="eyebrow">Your MarketMate account</p>
                    <h2 id="auth-title">
                      {authMode === 'login' ? 'Welcome back'
                        : authMode === 'register' ? 'Create your account'
                          : authMode === 'forgot' ? 'Reset your password'
                            : authMode === 'reset' ? 'Choose a new password'
                              : 'Resend verification email'}
                    </h2>
                  </div>
                  <button type="button" className="modal-close" aria-label="Close sign in" onClick={() => setShowAuth(false)}>
                    ×
                  </button>
                </div>
              {(authMode === 'login' || authMode === 'register') && (
                <div className="auth-tabs">
                  <button
                    type="button"
                    className={authMode === 'login' ? 'active' : ''}
                    onClick={() => setAuthMode('login')}
                  >
                    Login
                  </button>
                  <button
                    type="button"
                    className={authMode === 'register' ? 'active' : ''}
                    onClick={() => setAuthMode('register')}
                  >
                    Register
                  </button>
                </div>
              )}

              <form className="auth-form" onSubmit={handleSubmit}>
                {authMode === 'register' && (
                  <>
                    <label>
                      First name
                      <input
                        value={form.firstName}
                        required
                        onChange={(event) => setForm({ ...form, firstName: event.target.value })}
                      />
                    </label>
                    <label>
                      Last name
                      <input
                        value={form.lastName}
                        required
                        onChange={(event) => setForm({ ...form, lastName: event.target.value })}
                      />
                    </label>
                  </>
                )}

                <label>
                  Email
                  <input
                    type="email"
                    value={form.email}
                    required
                    onChange={(event) => setForm({ ...form, email: event.target.value })}
                  />
                </label>

                {authMode !== 'forgot' && authMode !== 'resend' && (
                  <label>
                    {authMode === 'reset' ? 'New password' : 'Password'}
                    <input
                      type="password"
                      value={form.password}
                      required
                      minLength={authMode === 'register' || authMode === 'reset' ? 12 : undefined}
                      autoComplete={authMode === 'reset' ? 'new-password' : 'current-password'}
                      onChange={(event) => setForm({ ...form, password: event.target.value })}
                    />
                  </label>
                )}

                <button type="submit" className="primary auth-submit">
                  {authMode === 'login' ? 'Sign in'
                    : authMode === 'register' ? 'Create account'
                      : authMode === 'forgot' ? 'Send reset instructions'
                        : authMode === 'resend' ? 'Send verification link'
                          : 'Update password'}
                </button>
              </form>

                {authMode === 'login' && (
                  <>
                    <button type="button" className="text-button" onClick={() => setAuthMode('forgot')}>
                      Forgot password?
                    </button>
                    <button type="button" className="text-button" onClick={() => setAuthMode('resend')}>
                      Resend verification email
                    </button>
                  </>
                )}
                {(authMode === 'forgot' || authMode === 'resend' || authMode === 'reset') && (
                  <button type="button" className="text-button" onClick={() => setAuthMode('login')}>
                    Back to sign in
                  </button>
                )}
                {authMessage && <p className="auth-message" role="status">{authMessage}</p>}
              </aside>
            </div>
          )}

          {showAdmin && loggedInUser?.role === 'Admin' && (
            <section className="admin-panel" id="admin">
              <div className="section-header">
                <div>
                  <p className="eyebrow">Admin</p>
                  <h3>{({
                    overview: 'Store overview',
                    catalog: 'Catalog management',
                    inventory: 'Inventory management',
                    orders: 'Order fulfillment',
                    payments: 'Payments and returns',
                    notifications: 'Notifications',
                    reports: 'Sales and operations reports',
                    content: 'Storefront content',
                    support: 'Customer support',
                    pricing: 'Pricing rules',
                    security: 'Audit and security',
                  } as Record<string, string>)[adminPage] ?? 'Admin workspace'}</h3>
                </div>
                <button
                  type="button"
                  className="secondary"
                  onClick={() => navigateStorefront()}
                >
                  Back to storefront
                </button>
              </div>

              <nav className="admin-page-nav" aria-label="Admin pages">
                {[
                  ['overview', 'Overview'],
                  ['catalog', 'Catalog'],
                  ['inventory', 'Inventory'],
                  ['orders', 'Orders'],
                  ['payments', 'Payments & returns'],
                  ['notifications', 'Notifications'],
                  ['reports', 'Reports'],
                  ['content', 'Content'],
                  ['support', 'Support'],
                  ['pricing', 'Pricing'],
                  ['security', 'Audit & security'],
                ].map(([pageName, label]) => (
                  <button
                    key={pageName}
                    type="button"
                    className={`admin-page-link ${adminPage === pageName ? 'active' : ''}`}
                    aria-current={adminPage === pageName ? 'page' : undefined}
                    onClick={() => navigateAdminPage(pageName)}
                  >
                    {label}
                  </button>
                ))}
              </nav>

              <section className="admin-dashboard" aria-label="Store performance dashboard" hidden={adminPage !== 'overview'}>
                {adminDashboardError && <p className="order-history-error" role="alert">{adminDashboardError}</p>}
                <div className="dashboard-metrics">
                  <article className="dashboard-metric">
                    <span>USD net captured</span>
                    <strong>USD {adminDashboard?.paidRevenue.toFixed(2) ?? '—'}</strong>
                    <small>Captured USD payments less refunds; excludes COD and disputed payments</small>
                  </article>
                  <article className="dashboard-metric">
                    <span>Orders</span>
                    <strong>{adminDashboard?.totalOrders ?? '—'}</strong>
                    <small>{adminDashboard?.pendingOrders ?? 0} pending / processing</small>
                  </article>
                  <article className="dashboard-metric">
                    <span>Customers</span>
                    <strong>{adminDashboard?.totalCustomers ?? '—'}</strong>
                    <small>Registered accounts</small>
                  </article>
                  <article className="dashboard-metric">
                    <span>Active products</span>
                    <strong>{adminDashboard?.activeProducts ?? '—'}</strong>
                    <small>
                      {adminLowStock === null
                        ? 'Loading stock watch'
                        : `${adminLowStock.length} product/variant SKUs at or below 5`}
                    </small>
                  </article>
                  <article className="dashboard-metric">
                    <span>Customer rating</span>
                    <strong>
                      {adminDashboard ? `${adminDashboard.averageRating.toFixed(1)} ★` : '—'}
                    </strong>
                    <small>{adminDashboard?.totalReviews ?? 0} published reviews</small>
                  </article>
                </div>

                {adminDashboard && (
                  <div className="dashboard-detail-grid">
                    <section className="dashboard-card dashboard-revenue">
                      <div className="dashboard-card-heading">
                        <div>
                          <h4>Revenue trend</h4>
                          <p>Captured USD payments before refunds · last 7 days</p>
                        </div>
                        <strong>USD {adminDashboard.paidRevenue.toFixed(2)} total</strong>
                      </div>
                      <div className="revenue-chart" role="img" aria-label="Daily paid revenue over the last seven days">
                        {adminDashboard.revenueByDay.map((day) => {
                          const maximum = Math.max(...adminDashboard.revenueByDay.map((entry) => entry.revenue), 1);
                          const height = Math.max((day.revenue / maximum) * 100, day.revenue > 0 ? 10 : 3);
                          return (
                            <div className="revenue-day" key={day.date} title={`${day.date}: USD ${day.revenue.toFixed(2)}`}>
                              <strong>{day.revenue > 0 ? `$${day.revenue.toFixed(0)}` : ''}</strong>
                              <span className="revenue-bar-track">
                                <span className="revenue-bar" style={{ height: `${height}%` }} />
                              </span>
                              <small>{new Date(`${day.date}T00:00:00Z`).toLocaleDateString(undefined, { weekday: 'short', timeZone: 'UTC' })}</small>
                            </div>
                          );
                        })}
                      </div>
                    </section>

                    <section className="dashboard-card dashboard-status-card">
                      <div className="dashboard-card-heading">
                        <div>
                          <h4>Order status</h4>
                          <p>All recorded orders</p>
                        </div>
                      </div>
                      {adminDashboard.ordersByStatus.length > 0 ? (
                        <div className="dashboard-status-list">
                          {adminDashboard.ordersByStatus.map((status) => (
                            <div key={status.status}>
                              <span className={`order-status status-${status.status.toLowerCase()}`}>{getOrderStatusLabel(status.status)}</span>
                              <strong>{status.count}</strong>
                            </div>
                          ))}
                        </div>
                      ) : (
                        <p className="empty-cart">No order data yet.</p>
                      )}
                    </section>

                    <section className="dashboard-card dashboard-stock-card">
                      <div className="dashboard-card-heading">
                        <div>
                          <h4>Stock watch</h4>
                          <p>Product and variant SKUs with five or fewer units</p>
                        </div>
                      </div>
                      {adminInventoryError ? (
                        <p className="order-history-error" role="alert">{adminInventoryError}</p>
                      ) : adminLowStock === null ? (
                        <p className="empty-cart">Loading stock levels…</p>
                      ) : adminLowStock.length > 0 ? (
                        <div className="dashboard-stock-list">
                          {adminLowStock.map((item) => (
                            <div key={item.productVariantId ?? item.productId}>
                              <span>
                                {item.productName}
                                <small>{item.productVariantId ? 'Variant' : 'Product'} · SKU {item.sku}</small>
                              </span>
                              <strong className={item.stockQuantity === 0 ? 'stock-empty' : 'stock-low'}>
                                {item.stockQuantity === 0 ? 'Out of stock' : `${item.stockQuantity} left`}
                              </strong>
                            </div>
                          ))}
                        </div>
                      ) : (
                        <p className="empty-cart">No low-stock SKUs. Nice work!</p>
                      )}
                    </section>

                    <section className="dashboard-card dashboard-review-card">
                      <div className="dashboard-card-heading">
                        <div>
                          <h4>Customer reviews</h4>
                          <p>Recent verified-purchase feedback · {adminDashboard.totalReviews} published</p>
                        </div>
                        <strong>{adminDashboard.averageRating.toFixed(1)} ★</strong>
                      </div>
                      {adminDashboard.recentReviews.length > 0 ? (
                        <div className="dashboard-review-list">
                          {adminDashboard.recentReviews.map((review) => (
                            <article className={`dashboard-review ${review.isVisible ? '' : 'is-hidden'}`} key={review.id}>
                              <div className="dashboard-review-heading">
                                <div>
                                  <strong>{review.productName}</strong>
                                  <span>{'★'.repeat(review.rating)}{'☆'.repeat(5 - review.rating)} · {review.customerName}</span>
                                </div>
                                <span className={`review-visibility ${review.isVisible ? 'published' : 'hidden'}`}>
                                  {review.isVisible ? 'Published' : 'Unpublished'}
                                </span>
                              </div>
                              <h5>{review.title}</h5>
                              <p>{review.comment}</p>
                              <div className="dashboard-review-footer">
                                <small>{formatOrderDate(review.createdAtUtc, { year: 'numeric', month: 'short', day: 'numeric' })} · Verified purchase</small>
                                <button type="button" className="secondary small-button" onClick={() => void moderateReview(review)}>
                                  {review.isVisible ? 'Hide review' : 'Publish review'}
                                </button>
                              </div>
                            </article>
                          ))}
                        </div>
                      ) : (
                        <p className="empty-cart">Customer reviews will appear here.</p>
                      )}
                    </section>
                  </div>
                )}
              </section>

              <section className="admin-list module-management" aria-label="Returns administration" hidden={adminPage !== 'payments'}>
                <div className="section-header">
                  <div>
                    <h4>Returns and refunds</h4>
                    <p>Review requests, record inspection/restocking, then initiate eligible captured-payment refunds.</p>
                  </div>
                  <button type="button" className="secondary small-button" onClick={() => void loadAdminReturns()}>
                    Refresh
                  </button>
                </div>
                {adminReturnsError && <p className="order-history-error" role="alert">{adminReturnsError}</p>}
                {adminReturnRequests.length > 0 ? (
                  <div className="module-record-list">
                    {adminReturnRequests.map((request) => (
                      <article key={request.id}>
                        <div className="module-record-heading">
                          <div>
                            <strong>{request.orderNumber} · {request.status}</strong>
                            <span>{request.items.map((item) =>
                              `${item.productName}${item.variantName ? ` · ${item.variantName}` : ''} × ${item.quantity}`).join(' · ')}</span>
                            <small>{request.reason}</small>
                          </div>
                          <time dateTime={request.createdAtUtc}>
                            {formatOrderDate(request.createdAtUtc, { year: 'numeric', month: 'short', day: 'numeric' })}
                          </time>
                        </div>
                        {request.decisionNote && <p>Decision: {request.decisionNote}</p>}
                        {request.inspectionNote && <p>Inspection: {request.inspectionNote}</p>}
                        {request.status === 'Submitted' && (
                          <div className="module-record-actions">
                            <button type="button" className="primary small-button" onClick={() => void decideAdminReturn(request, true)}>
                              Approve
                            </button>
                            <button type="button" className="secondary small-button" onClick={() => void decideAdminReturn(request, false)}>
                              Reject
                            </button>
                          </div>
                        )}
                        {request.status === 'Approved' && (
                          <div className="return-inspection-list">
                            {request.items.map((item) => (
                              <label key={item.returnItemId}>
                                <input
                                  type="checkbox"
                                  checked={returnRestockSelection[item.returnItemId] ?? false}
                                  onChange={(event) => setReturnRestockSelection((current) => ({
                                    ...current,
                                    [item.returnItemId]: event.target.checked,
                                  }))}
                                />
                                Restock {item.productName}{item.variantName ? ` · ${item.variantName}` : ''} × {item.quantity}
                              </label>
                            ))}
                            <button type="button" className="secondary small-button" onClick={() => void inspectAdminReturn(request)}>
                              Record inspection
                            </button>
                          </div>
                        )}
                        {request.status === 'Inspected' && (
                          <button type="button" className="primary small-button" onClick={() => void refundAdminReturn(request)}>
                            Initiate eligible refund
                          </button>
                        )}
                        <details>
                          <summary>Status timeline</summary>
                          <ol>
                            {request.statusHistory.map((entry) => (
                              <li key={entry.id}>
                                {entry.status} · {formatOrderDate(entry.occurredAtUtc)} · {entry.description}
                              </li>
                            ))}
                          </ol>
                        </details>
                      </article>
                    ))}
                  </div>
                ) : (
                  <p className="empty-cart">No return requests to review.</p>
                )}
              </section>

              <section className="admin-list module-management" aria-label="Notification administration" hidden={adminPage !== 'notifications'}>
                <div className="section-header">
                  <div>
                    <h4>Notification management</h4>
                    <p>Configure transactional templates and monitor delivery retries.</p>
                  </div>
                  <button type="button" className="secondary small-button" onClick={() => void loadAdminNotifications()}>
                    Refresh
                  </button>
                </div>
                {adminNotificationsError && <p className="order-history-error" role="alert">{adminNotificationsError}</p>}
                {adminNotificationsMessage && <p className="auth-message" role="status">{adminNotificationsMessage}</p>}
                <div className="notification-template-list">
                  {adminNotificationTemplates.map((template) => (
                    <article key={template.id}>
                      <div className="module-record-heading">
                        <strong>{template.key}</strong>
                        <label>
                          <input
                            type="checkbox"
                            checked={template.isEnabled}
                            onChange={(event) => setAdminNotificationTemplates((current) => current.map((item) =>
                              item.id === template.id ? { ...item, isEnabled: event.target.checked } : item))}
                          />
                          Enabled
                        </label>
                      </div>
                      <label>
                        Subject
                        <input
                          maxLength={300}
                          value={template.subjectTemplate}
                          onChange={(event) => setAdminNotificationTemplates((current) => current.map((item) =>
                            item.id === template.id ? { ...item, subjectTemplate: event.target.value } : item))}
                        />
                      </label>
                      <label>
                        HTML body template
                        <textarea
                          maxLength={12000}
                          value={template.bodyTemplate}
                          onChange={(event) => setAdminNotificationTemplates((current) => current.map((item) =>
                            item.id === template.id ? { ...item, bodyTemplate: event.target.value } : item))}
                        />
                      </label>
                      <button type="button" className="secondary small-button" onClick={() => void updateAdminNotificationTemplate(template)}>
                        Save template
                      </button>
                    </article>
                  ))}
                </div>
                <div className="module-record-list notification-delivery-list">
                  <h5>Recent delivery jobs</h5>
                  {adminNotificationLogs.map((job) => (
                    <article key={job.jobId}>
                      <div className="module-record-heading">
                        <div>
                          <strong>{job.templateKey} · {job.jobStatus}</strong>
                          <span>{job.recipient} · {job.attempts.length} attempt(s)</span>
                          {job.lastError && <small>{job.lastError}</small>}
                        </div>
                        {job.jobStatus === 'Failed' && (
                          <button type="button" className="secondary small-button" onClick={() => void retryAdminNotification(job.jobId)}>
                            Retry
                          </button>
                        )}
                      </div>
                    </article>
                  ))}
                  {adminNotificationLogs.length === 0 && <p className="empty-cart">No delivery jobs yet.</p>}
                </div>
              </section>

              <section className="admin-list module-management" aria-label="Admin sales reporting" hidden={adminPage !== 'reports'}>
                <div className="section-header">
                  <div>
                    <h4>Sales and operations reports</h4>
                    <p>Inclusive UTC date range · financial totals are grouped by currency.</p>
                  </div>
                </div>
                {adminReportError && <p className="order-history-error" role="alert">{adminReportError}</p>}
                <div className="report-filter-row">
                  <label>From (UTC)<input type="date" value={adminReportFrom} onChange={(event) => setAdminReportFrom(event.target.value)} /></label>
                  <label>To (UTC)<input type="date" value={adminReportTo} onChange={(event) => setAdminReportTo(event.target.value)} /></label>
                  <button type="button" className="primary small-button" onClick={() => void loadAdminReport()}>Run report</button>
                </div>
                {adminReport && (
                  <>
                    <div className="report-export-actions">
                      <button type="button" className="secondary small-button" onClick={() => void downloadAdminReport('orders')}>Export orders CSV</button>
                      <button type="button" className="secondary small-button" onClick={() => void downloadAdminReport('products')}>Export product CSV</button>
                      <button type="button" className="secondary small-button" onClick={() => void downloadAdminReport('categories')}>Export category CSV</button>
                    </div>
                    <div className="report-currency-grid">
                      {adminReport.totalsByCurrency.map((total) => (
                        <article key={total.currency}>
                          <strong>{total.currency}</strong>
                          <span>Gross merchandise sales {total.grossSales.toFixed(2)}</span>
                          <span>Product and promotion discounts {total.discounts.toFixed(2)} · tax {total.tax.toFixed(2)}</span>
                          <span>Shipping {total.shipping.toFixed(2)} · refunds {total.refunds.toFixed(2)}</span>
                          <b>Net merchandise sales {total.netSales.toFixed(2)}</b>
                        </article>
                      ))}
                      {adminReport.totalsByCurrency.length === 0 && <p>No completed sales or refunds for this date range.</p>}
                    </div>
                    <div className="report-grid">
                      <article>
                        <h5>Order status distribution</h5>
                        {adminReport.ordersByStatus.map((row) => <p key={row.status}>{row.status}: {row.count}</p>)}
                      </article>
                      <article>
                        <h5>Payment failures</h5>
                        {adminReport.paymentFailures.map((row) => <p key={row.currency}>{row.currency}: {row.count} · {row.amount.toFixed(2)}</p>)}
                        {adminReport.paymentFailures.length === 0 && <p>No failed payments.</p>}
                      </article>
                      <article>
                        <h5>Top products</h5>
                        {adminReport.topProducts.map((row) => <p key={`${row.productId}-${row.currency}`}>{row.productName}: {row.unitsSold} · {row.currency} {row.grossSales.toFixed(2)}</p>)}
                      </article>
                      <article>
                        <h5>Category sales</h5>
                        {adminReport.categorySales.map((row) => <p key={`${row.categoryId}-${row.currency}`}>{row.categoryName}: {row.unitsSold} · {row.currency} {row.grossSales.toFixed(2)}</p>)}
                      </article>
                    </div>
                    <div className="module-record-list">
                      <h5>Fulfillment delays</h5>
                      {adminReport.fulfillmentDelays.map((row) => (
                        <article key={row.shipmentId ?? row.orderId}>
                          <strong>{row.orderNumber} · {row.sellerName} · {row.status}</strong>
                          <span>ETA {row.estimatedDeliveryAtUtc ? formatOrderDate(row.estimatedDeliveryAtUtc) : 'not set'} · {row.currency}</span>
                        </article>
                      ))}
                      {adminReport.fulfillmentDelays.length === 0 && <p>No overdue deliveries in this order date range.</p>}
                    </div>
                  </>
                )}
              </section>

              <section className="admin-list module-management" aria-label="Content management" hidden={adminPage !== 'content'}>
                <div className="section-header">
                  <div>
                    <h4>Storefront information pages</h4>
                    <p>Draft, preview, schedule, publish, and restore versioned pages. Text is rendered as plain text; raw HTML is not accepted as rich content.</p>
                  </div>
                  <button
                    type="button"
                    className="secondary small-button"
                    onClick={() => {
                      setEditingContentPageId(null);
                      setAdminContentHistory([]);
                      setContentPagePreview(false);
                      setContentForm({ slug: '', title: '', summary: '', text: '', imageUrl: '', linkUrl: '', status: 'Draft', scheduledAtUtc: '', changeReason: '' });
                    }}
                  >
                    New page
                  </button>
                </div>
                {adminContentError && <p className="order-history-error" role="alert">{adminContentError}</p>}
                {adminContentMessage && <p className="auth-message" role="status">{adminContentMessage}</p>}
                <div className="cms-page-list">
                  {adminContentPages.map((page) => (
                    <button key={page.id} type="button" className="secondary cms-page-choice" onClick={() => void editAdminContentPage(page)}>
                      <strong>{page.title}</strong><span>/{page.slug} · {page.status} · v{page.version}</span>
                    </button>
                  ))}
                  {adminContentPages.length === 0 && <p className="empty-cart">No content pages yet.</p>}
                </div>
                <form className="cms-editor" onSubmit={(event) => void saveAdminContentPage(event)}>
                  <label>Slug
                    <input required maxLength={160} pattern="[a-z0-9]+(-[a-z0-9]+)*" value={contentForm.slug} onChange={(event) => setContentForm((current) => ({ ...current, slug: event.target.value }))} />
                  </label>
                  <label>Title
                    <input required maxLength={180} value={contentForm.title} onChange={(event) => setContentForm((current) => ({ ...current, title: event.target.value }))} />
                  </label>
                  <label>Summary
                    <input maxLength={500} value={contentForm.summary} onChange={(event) => setContentForm((current) => ({ ...current, summary: event.target.value }))} />
                  </label>
                  <label>Page text
                    <textarea required maxLength={12000} value={contentForm.text} onChange={(event) => setContentForm((current) => ({ ...current, text: event.target.value }))} />
                  </label>
                  <label>Optional HTTPS image URL
                    <input type="url" placeholder="https://…" value={contentForm.imageUrl} onChange={(event) => setContentForm((current) => ({ ...current, imageUrl: event.target.value }))} />
                  </label>
                  <label>Optional HTTPS link URL
                    <input type="url" placeholder="https://…" value={contentForm.linkUrl} onChange={(event) => setContentForm((current) => ({ ...current, linkUrl: event.target.value }))} />
                  </label>
                  <div className="report-filter-row">
                    <label>Publication
                      <select value={contentForm.status} onChange={(event) => setContentForm((current) => ({ ...current, status: event.target.value as AdminContentPage['status'] }))}>
                        <option value="Draft">Draft</option><option value="Scheduled">Scheduled</option><option value="Published">Published</option>
                      </select>
                    </label>
                    {contentForm.status === 'Scheduled' && (
                      <label>Publish at
                        <input required type="datetime-local" value={contentForm.scheduledAtUtc} onChange={(event) => setContentForm((current) => ({ ...current, scheduledAtUtc: event.target.value }))} />
                      </label>
                    )}
                  </div>
                  <label>Change reason
                    <input required maxLength={500} value={contentForm.changeReason} onChange={(event) => setContentForm((current) => ({ ...current, changeReason: event.target.value }))} />
                  </label>
                  <div className="report-export-actions">
                    <button type="submit" className="primary small-button">{editingContentPageId ? 'Save new version' : 'Create page'}</button>
                    <button type="button" className="secondary small-button" onClick={() => setContentPagePreview((current) => !current)}>
                      {contentPagePreview ? 'Close preview' : 'Preview draft'}
                    </button>
                  </div>
                  {contentPagePreview && (
                    <article className="content-page-preview">
                      <p className="eyebrow">Preview · {contentForm.status}</p>
                      <h5>{contentForm.title || 'Untitled page'}</h5>
                      <p>{contentForm.summary}</p>
                      {contentForm.imageUrl && <img src={contentForm.imageUrl} alt={contentForm.title} referrerPolicy="no-referrer" />}
                      <p className="content-plain-text">{contentForm.text}</p>
                      {contentForm.linkUrl && <a href={contentForm.linkUrl} target="_blank" rel="noreferrer">{contentForm.title || contentForm.linkUrl}</a>}
                    </article>
                  )}
                </form>
                {editingContentPageId && adminContentHistory.length > 0 && (
                  <details>
                    <summary>Version history and rollback</summary>
                    <ol>
                      {adminContentHistory.map((version) => (
                        <li key={version.id}>
                          v{version.version} · {version.changeReason} · {formatOrderDate(version.createdAtUtc)}
                          {version.version !== adminContentPages.find((page) => page.id === editingContentPageId)?.version && (
                            <button type="button" className="order-link" onClick={() => void rollbackAdminContentPage(version.version)}>Restore</button>
                          )}
                        </li>
                      ))}
                    </ol>
                  </details>
                )}
              </section>

              <section className="admin-list module-management" aria-label="Support desk" hidden={adminPage !== 'support'}>
                <div className="section-header">
                  <div><h4>Customer support desk</h4><p>Search tickets or orders, then make auditable assignment, priority, status, and reply updates.</p></div>
                  <button type="button" className="secondary small-button" onClick={() => void loadAdminSupportTickets()}>Refresh</button>
                </div>
                {adminSupportError && <p className="order-history-error" role="alert">{adminSupportError}</p>}
                {adminSupportMessage && <p className="auth-message" role="status">{adminSupportMessage}</p>}
                <div className="report-filter-row">
                  <label>Search tickets<input value={adminSupportQuery} onChange={(event) => setAdminSupportQuery(event.target.value)} placeholder="Ticket, email, order number, or name" /></label>
                  <label>Status
                    <select value={adminSupportStatus} onChange={(event) => setAdminSupportStatus(event.target.value)}>
                      <option value="">All statuses</option>{['Open', 'InProgress', 'WaitingForCustomer', 'Resolved', 'Closed'].map((status) => <option key={status}>{status}</option>)}
                    </select>
                  </label>
                  <button type="button" className="secondary small-button" onClick={() => void loadAdminSupportTickets()}>Search</button>
                </div>
                <form className="report-filter-row" onSubmit={(event) => void searchAdminSupportOrders(event)}>
                  <label>Search orders<input required value={adminSupportOrderQuery} onChange={(event) => setAdminSupportOrderQuery(event.target.value)} placeholder="Order number or customer email" /></label>
                  <button type="submit" className="secondary small-button">Find orders</button>
                </form>
                {adminSupportOrderResults.map((order) => (
                  <article className="support-order-result" key={order.id}>
                    <strong>{order.orderNumber} · {order.status}</strong>
                    <span>{order.customerName} · {order.customerEmail} · {order.currency} {order.totalAmount.toFixed(2)}</span>
                    <small>Payments: {order.paymentStatuses.join(', ') || 'none'} · Shipments: {order.shipmentStatuses.join(', ') || 'none'}</small>
                    <details><summary>Order timeline</summary><ol>{order.orderTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                    <details><summary>Payment timeline</summary><ol>{order.paymentTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                    <details><summary>Shipment timeline</summary><ol>{order.shipmentTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                  </article>
                ))}
                <div className="support-ticket-list">
                  {adminSupportTickets.map((ticket) => (
                    <article key={ticket.id} className={selectedAdminSupportTicketId === ticket.id ? 'is-selected' : ''}>
                      <div className="module-record-heading">
                        <div>
                          <strong>{ticket.ticketNumber} · {ticket.subject}</strong>
                          <span>{ticket.customerName} · {ticket.customerEmail} · {ticket.status} · {ticket.priority}</span>
                        </div>
                        <button type="button" className="secondary small-button" onClick={() => setSelectedAdminSupportTicketId(ticket.id)}>Open</button>
                      </div>
                      {selectedAdminSupportTicketId === ticket.id && (
                        <>
                          {ticket.order && (
                            <>
                              <p>Order {ticket.order.orderNumber}: {ticket.order.status} · payments {ticket.order.paymentStatuses.join(', ') || 'none'} · shipments {ticket.order.shipmentStatuses.join(', ') || 'none'}</p>
                              <details><summary>Order timeline</summary><ol>{ticket.order.orderTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                              <details><summary>Payment timeline</summary><ol>{ticket.order.paymentTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                              <details><summary>Shipment timeline</summary><ol>{ticket.order.shipmentTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                            </>
                          )}
                          <div className="report-filter-row">
                            <label>Status
                              <select value={ticket.status} onChange={(event) => void updateAdminSupportTicket(ticket, { status: event.target.value })}>
                                {['Open', 'InProgress', 'WaitingForCustomer', 'Resolved', 'Closed'].map((status) => <option key={status}>{status}</option>)}
                              </select>
                            </label>
                            <label>Priority
                              <select value={ticket.priority} onChange={(event) => void updateAdminSupportTicket(ticket, { priority: event.target.value })}>
                                {['Low', 'Normal', 'High', 'Urgent'].map((priority) => <option key={priority}>{priority}</option>)}
                              </select>
                            </label>
                            <button type="button" className="secondary small-button" onClick={() => void updateAdminSupportTicket(ticket, { assignedToId: loggedInUser?.id ?? null })}>Assign to me</button>
                            <label>Assign staff user ID
                              <input value={supportAssigneeId} onChange={(event) => setSupportAssigneeId(event.target.value)} placeholder="Admin or Support user GUID" />
                            </label>
                            <button type="button" className="secondary small-button" disabled={!supportAssigneeId.trim()} onClick={() => void updateAdminSupportTicket(ticket, { assignedToId: supportAssigneeId.trim() })}>Assign</button>
                            <button type="button" className="secondary small-button" onClick={() => void updateAdminSupportTicket(ticket, { escalate: true })}>Escalate</button>
                          </div>
                          <ol className="support-message-list">
                            {ticket.messages.map((message) => (
                              <li key={message.id} className={message.isInternal ? 'internal-note' : ''}>
                                <strong>{message.isInternal ? 'Internal note' : message.authorRole} · {formatOrderDate(message.createdAtUtc)}</strong>
                                <p>{message.body}</p>
                              </li>
                            ))}
                          </ol>
                          <label>Reply or internal note
                            <textarea value={adminSupportReply} onChange={(event) => setAdminSupportReply(event.target.value)} />
                          </label>
                          <label className="checkbox-row"><input type="checkbox" checked={adminSupportInternalNote} onChange={(event) => setAdminSupportInternalNote(event.target.checked)} />Internal note only</label>
                          <button type="button" className="primary small-button" onClick={() => void replyAsSupportAgent()}>{adminSupportInternalNote ? 'Add internal note' : 'Send customer reply'}</button>
                          <details><summary>Ticket status timeline</summary><ol>{ticket.statusHistory.map((history) => <li key={history.id}>{history.status} · {history.description} · {formatOrderDate(history.occurredAtUtc)}</li>)}</ol></details>
                        </>
                      )}
                    </article>
                  ))}
                  {adminSupportTickets.length === 0 && <p className="empty-cart">No matching support tickets.</p>}
                </div>
              </section>

              <section className="admin-pricing" aria-label="Pricing, coupons, tax, and shipping rules" hidden={adminPage !== 'pricing'}>
                <div className="section-header">
                  <div>
                    <p className="eyebrow">Pricing rules</p>
                    <h3>Coupons, tax, and shipping</h3>
                  </div>
                </div>
                {pricingAdminError && <p className="checkout-message" role="alert">{pricingAdminError}</p>}
                {pricingAdminMessage && <p className="portal-message" role="status">{pricingAdminMessage}</p>}
                <div className="admin-grid">
                  <form className="admin-form" onSubmit={(event) => void createPromotion(event)}>
                    <h4>Create a coupon</h4>
                    <label>
                      Coupon code
                      <input
                        required
                        maxLength={40}
                        pattern="[A-Za-z0-9_-]+"
                        value={promotionForm.code}
                        onChange={(event) => setPromotionForm({ ...promotionForm, code: event.target.value })}
                      />
                    </label>
                    <label>
                      Discount type
                      <select
                        value={promotionForm.discountType}
                        onChange={(event) => setPromotionForm({
                          ...promotionForm,
                          discountType: event.target.value as AdminPromotion['discountType'],
                        })}
                      >
                        <option value="Percentage">Percentage</option>
                        <option value="FixedAmount">Fixed amount</option>
                      </select>
                    </label>
                    <label>
                      Discount value
                      <input
                        type="number"
                        required
                        min="0.01"
                        max={promotionForm.discountType === 'Percentage' ? 100 : undefined}
                        step="0.01"
                        value={promotionForm.discountValue}
                        onChange={(event) => setPromotionForm({ ...promotionForm, discountValue: Number(event.target.value) })}
                      />
                    </label>
                    <div className="checkout-form-row">
                      <label>
                        Currency
                        <input
                          required
                          minLength={3}
                          maxLength={3}
                          pattern="[A-Za-z]{3}"
                          value={promotionForm.currency}
                          onChange={(event) => setPromotionForm({ ...promotionForm, currency: event.target.value.toUpperCase() })}
                        />
                      </label>
                      <label>
                        Minimum subtotal
                        <input
                          type="number"
                          min="0"
                          step="0.01"
                          value={promotionForm.minimumSubtotal}
                          onChange={(event) => setPromotionForm({ ...promotionForm, minimumSubtotal: Number(event.target.value) })}
                        />
                      </label>
                    </div>
                    <div className="checkout-form-row">
                      <label>
                        Max redemptions
                        <input
                          type="number"
                          min="1"
                          value={promotionForm.maximumRedemptions}
                          onChange={(event) => setPromotionForm({ ...promotionForm, maximumRedemptions: event.target.value })}
                          placeholder="Unlimited"
                        />
                      </label>
                      <label>
                        Per customer
                        <input
                          type="number"
                          required
                          min="1"
                          max="100"
                          value={promotionForm.maximumRedemptionsPerCustomer}
                          onChange={(event) => setPromotionForm({
                            ...promotionForm,
                            maximumRedemptionsPerCustomer: Number(event.target.value),
                          })}
                        />
                      </label>
                    </div>
                    <label>
                      Duration (days)
                      <input
                        type="number"
                        required
                        min="1"
                        max="365"
                        value={promotionForm.durationDays}
                        onChange={(event) => setPromotionForm({ ...promotionForm, durationDays: Number(event.target.value) })}
                      />
                    </label>
                    <button type="submit" className="primary">Create coupon</button>
                  </form>

                  <form className="admin-form" onSubmit={(event) => void createTaxRule(event)}>
                    <h4>Configure destination tax and shipping</h4>
                    <div className="checkout-form-row">
                      <label>
                        Country code
                        <input
                          required
                          minLength={2}
                          maxLength={2}
                          pattern="[A-Za-z]{2}"
                          value={taxRuleForm.countryCode}
                          onChange={(event) => setTaxRuleForm({ ...taxRuleForm, countryCode: event.target.value.toUpperCase() })}
                        />
                      </label>
                      <label>
                        Currency
                        <input
                          required
                          minLength={3}
                          maxLength={3}
                          pattern="[A-Za-z]{3}"
                          value={taxRuleForm.currency}
                          onChange={(event) => setTaxRuleForm({ ...taxRuleForm, currency: event.target.value.toUpperCase() })}
                        />
                      </label>
                    </div>
                    <div className="checkout-form-row">
                      <label>
                        Tax rate (%)
                        <input
                          type="number"
                          required
                          min="0"
                          max="100"
                          step="0.01"
                          value={taxRuleForm.taxRatePercentage}
                          onChange={(event) => setTaxRuleForm({ ...taxRuleForm, taxRatePercentage: Number(event.target.value) })}
                        />
                      </label>
                      <label>
                        Initial Standard delivery fee
                        <input
                          type="number"
                          required
                          min="0"
                          step="0.01"
                          value={taxRuleForm.shippingFee}
                          onChange={(event) => setTaxRuleForm({ ...taxRuleForm, shippingFee: Number(event.target.value) })}
                        />
                      </label>
                    </div>
                    <label>
                      Standard estimated delivery (days)
                      <input
                        type="number"
                        required
                        min="1"
                        max="365"
                        value={taxRuleForm.estimatedDeliveryDays}
                        onChange={(event) => setTaxRuleForm({ ...taxRuleForm, estimatedDeliveryDays: Number(event.target.value) })}
                      />
                    </label>
                    <p className="admin-form-hint">Tax rates are business-configured. Saving creates the initial Standard delivery option; configure additional methods and delivery estimates below.</p>
                    <button type="submit" className="primary">Save tax and shipping rule</button>
                  </form>
                  <form className="admin-form" onSubmit={(event) => void createShippingOption(event)}>
                    <h4>Add a delivery method</h4>
                    <div className="checkout-form-row">
                      <label>
                        Country code
                        <input
                          required
                          minLength={2}
                          maxLength={2}
                          pattern="[A-Za-z]{2}"
                          value={shippingOptionForm.countryCode}
                          onChange={(event) => setShippingOptionForm({ ...shippingOptionForm, countryCode: event.target.value.toUpperCase() })}
                        />
                      </label>
                      <label>
                        Currency
                        <input
                          required
                          minLength={3}
                          maxLength={3}
                          pattern="[A-Za-z]{3}"
                          value={shippingOptionForm.currency}
                          onChange={(event) => setShippingOptionForm({ ...shippingOptionForm, currency: event.target.value.toUpperCase() })}
                        />
                      </label>
                    </div>
                    <label>
                      Method name
                      <input
                        required
                        maxLength={80}
                        placeholder="Express"
                        value={shippingOptionForm.name}
                        onChange={(event) => setShippingOptionForm({ ...shippingOptionForm, name: event.target.value })}
                      />
                    </label>
                    <div className="checkout-form-row">
                      <label>
                        Fee
                        <input
                          type="number"
                          required
                          min="0"
                          step="0.01"
                          value={shippingOptionForm.fee}
                          onChange={(event) => setShippingOptionForm({ ...shippingOptionForm, fee: Number(event.target.value) })}
                        />
                      </label>
                      <label>
                        Estimated days
                        <input
                          type="number"
                          required
                          min="1"
                          max="365"
                          value={shippingOptionForm.estimatedDeliveryDays}
                          onChange={(event) => setShippingOptionForm({ ...shippingOptionForm, estimatedDeliveryDays: Number(event.target.value) })}
                        />
                      </label>
                    </div>
                    <button type="submit" className="primary">Add delivery method</button>
                  </form>
                </div>
                <div className="admin-grid">
                  <div className="admin-list">
                    <h4>Coupon promotions</h4>
                    {adminPromotions.map((promotion) => (
                      <article className="admin-item" key={promotion.id}>
                        <div>
                          <strong>{promotion.code}</strong>
                          <span>
                            {promotion.discountType === 'Percentage'
                              ? `${promotion.discountValue}%`
                              : `${promotion.currency} ${promotion.discountValue.toFixed(2)}`}
                            {' · '}{promotion.isActive ? 'Active' : 'Inactive'}
                          </span>
                          <small>
                            {promotion.redemptionCount} used · {promotion.maximumRedemptions === null ? 'Unlimited' : `Max ${promotion.maximumRedemptions}`}
                            {' · '}{promotion.maximumRedemptionsPerCustomer} per customer
                          </small>
                        </div>
                        {promotion.isActive && (
                          <button
                            type="button"
                            className="secondary small-button danger"
                            onClick={() => void deactivatePricingRule('promotions', promotion)}
                          >
                            Deactivate
                          </button>
                        )}
                      </article>
                    ))}
                    {adminPromotions.length === 0 && <p className="empty-cart">No coupon promotions configured.</p>}
                  </div>
                  <div className="admin-list">
                    <h4>Tax and shipping rules</h4>
                    {adminTaxRules.map((rule) => (
                      <article className="admin-item" key={rule.id}>
                        <div>
                          <strong>{rule.countryCode} · {rule.currency}</strong>
                          <span>{rule.taxRatePercentage.toFixed(2)}% tax · delivery methods configured separately</span>
                          <small>{rule.isActive ? 'Active' : 'Inactive'}</small>
                        </div>
                        {rule.isActive && (
                          <button
                            type="button"
                            className="secondary small-button danger"
                            onClick={() => void deactivatePricingRule('tax-rules', rule)}
                          >
                            Deactivate
                          </button>
                        )}
                      </article>
                    ))}
                    {adminTaxRules.length === 0 && <p className="empty-cart">No country/currency rules configured. Checkout needs an active matching rule.</p>}
                  </div>
                  <div className="admin-list">
                    <h4>Delivery methods</h4>
                    {adminShippingOptions.map((option) => (
                      <article className="admin-item" key={option.id}>
                        <form className="admin-form" onSubmit={(event) => void updateShippingOption(event, option)}>
                          <div className="checkout-form-row">
                            <label>
                              Country
                              <input name="countryCode" required minLength={2} maxLength={2} pattern="[A-Za-z]{2}" defaultValue={option.countryCode} />
                            </label>
                            <label>
                              Currency
                              <input name="currency" required minLength={3} maxLength={3} pattern="[A-Za-z]{3}" defaultValue={option.currency} />
                            </label>
                          </div>
                          <label>
                            Method
                            <input name="name" required maxLength={80} defaultValue={option.name} />
                          </label>
                          <div className="checkout-form-row">
                            <label>
                              Fee
                              <input name="fee" type="number" required min="0" step="0.01" defaultValue={option.fee} />
                            </label>
                            <label>
                              Estimated days
                              <input name="estimatedDeliveryDays" type="number" required min="1" max="365" defaultValue={option.estimatedDeliveryDays} />
                            </label>
                          </div>
                          <label className="admin-checkbox">
                            <input name="isActive" type="checkbox" defaultChecked={option.isActive} />
                            Active
                          </label>
                          <div className="checkout-actions">
                            <button type="submit" className="secondary small-button">Save method</button>
                            {option.isActive && (
                              <button
                                type="button"
                                className="secondary small-button danger"
                                onClick={() => void deactivatePricingRule('shipping-options', option)}
                              >
                                Deactivate
                              </button>
                            )}
                          </div>
                        </form>
                      </article>
                    ))}
                    {adminShippingOptions.length === 0 && <p className="empty-cart">No delivery methods configured. Create a tax rule first.</p>}
                  </div>
                </div>
              </section>

              <div
                className="admin-grid"
                hidden={!['catalog', 'inventory', 'orders', 'payments', 'security'].includes(adminPage)}
              >
                <form className="admin-form" onSubmit={handleAdminSubmit} hidden={adminPage !== 'catalog'}>
                  <h4>{adminForm.id ? 'Edit product' : 'Create product'}</h4>
                  <label>
                    Product name
                    <input value={adminForm.name} onChange={(event) => setAdminForm({ ...adminForm, name: event.target.value })} />
                  </label>
                  <label>
                    Brand
                    <input
                      value={adminForm.brand}
                      maxLength={120}
                      onChange={(event) => setAdminForm({ ...adminForm, brand: event.target.value })}
                    />
                  </label>
                  <label>
                    Slug
                    <input value={adminForm.slug} onChange={(event) => setAdminForm({ ...adminForm, slug: event.target.value })} />
                  </label>
                  <label>
                    SKU
                    <input
                      value={adminForm.sku}
                      maxLength={80}
                      required
                      onChange={(event) => setAdminForm({ ...adminForm, sku: event.target.value })}
                    />
                  </label>
                  <label>
                    Price
                    <input type="number" step="0.01" value={adminForm.price} onChange={(event) => setAdminForm({ ...adminForm, price: Number(event.target.value) })} />
                  </label>
                  <label>
                    Category
                    <select
                      value={adminForm.categoryId}
                      onChange={(event) => setAdminForm({ ...adminForm, categoryId: event.target.value })}
                      required
                    >
                      {shopCategories.map((category) => (
                        <option value={category.id} key={category.id}>{category.title}</option>
                      ))}
                    </select>
                  </label>
                  <label>
                    Discount percentage
                    <input
                      type="number"
                      min="0"
                      max="100"
                      step="0.01"
                      value={adminForm.discountPercentage}
                      onChange={(event) => setAdminForm({ ...adminForm, discountPercentage: Number(event.target.value) })}
                    />
                  </label>
                  <label>
                    Card / bank offer (display only)
                    <input
                      value={adminForm.cardOffer}
                      onChange={(event) => setAdminForm({ ...adminForm, cardOffer: event.target.value })}
                      placeholder="e.g. 10% off with select bank cards"
                    />
                  </label>
                  <label>
                    Seller name
                    <input
                      value={adminForm.sellerName}
                      maxLength={120}
                      required
                      onChange={(event) => setAdminForm({ ...adminForm, sellerName: event.target.value })}
                    />
                  </label>
                  <label>
                    Seller contact email
                    <input
                      type="email"
                      value={adminForm.sellerContactEmail}
                      maxLength={320}
                      required
                      onChange={(event) => setAdminForm({ ...adminForm, sellerContactEmail: event.target.value })}
                    />
                  </label>
                  <label>
                    Estimated delivery (days)
                    <input
                      type="number"
                      min="1"
                      max="90"
                      step="1"
                      value={adminForm.estimatedDeliveryDays}
                      required
                      onChange={(event) => setAdminForm({ ...adminForm, estimatedDeliveryDays: Number(event.target.value) })}
                    />
                  </label>
                  <label>
                    Stock quantity
                    <input type="number" value={adminForm.stockQuantity} onChange={(event) => setAdminForm({ ...adminForm, stockQuantity: Number(event.target.value) })} />
                  </label>
                  <section className="admin-list" aria-label="Product variants">
                    <h4>Variants</h4>
                    {adminForm.variants.map((variant, index) => (
                      <div className="admin-variant-editor" key={variant.id || index}>
                        <label>
                          Variant name / attributes
                          <input
                            required
                            maxLength={200}
                            value={variant.name}
                            placeholder="Natural · Large"
                            onChange={(event) => setAdminForm(current => ({
                              ...current,
                              variants: current.variants.map((item, itemIndex) =>
                                itemIndex === index ? { ...item, name: event.target.value } : item),
                            }))}
                          />
                        </label>
                        <label>
                          Variant SKU
                          <input
                            required
                            maxLength={80}
                            value={variant.sku}
                            onChange={(event) => setAdminForm(current => ({
                              ...current,
                              variants: current.variants.map((item, itemIndex) =>
                                itemIndex === index ? { ...item, sku: event.target.value } : item),
                            }))}
                          />
                        </label>
                        <div className="checkout-form-row">
                          <label>
                            Price override
                            <input
                              type="number"
                              min="0"
                              step="0.01"
                              value={variant.price ?? ''}
                              placeholder={`Product price ${adminForm.price}`}
                              onChange={(event) => setAdminForm(current => ({
                                ...current,
                                variants: current.variants.map((item, itemIndex) =>
                                  itemIndex === index
                                    ? { ...item, price: event.target.value === '' ? null : Number(event.target.value) }
                                    : item),
                              }))}
                            />
                          </label>
                          <label>
                            Discount override
                            <input
                              type="number"
                              min="0"
                              max="100"
                              step="0.01"
                              value={variant.discountPercentage ?? ''}
                              placeholder={`Product discount ${adminForm.discountPercentage}%`}
                              onChange={(event) => setAdminForm(current => ({
                                ...current,
                                variants: current.variants.map((item, itemIndex) =>
                                  itemIndex === index
                                    ? { ...item, discountPercentage: event.target.value === '' ? null : Number(event.target.value) }
                                    : item),
                              }))}
                            />
                          </label>
                        </div>
                        <label>
                          Variant stock
                          <input
                            type="number"
                            min="0"
                            step="1"
                            required
                            value={variant.stockQuantity}
                            onChange={(event) => setAdminForm(current => ({
                              ...current,
                              variants: current.variants.map((item, itemIndex) =>
                                itemIndex === index ? { ...item, stockQuantity: Number(event.target.value) } : item),
                            }))}
                          />
                        </label>
                        {adminForm.id && variant.id && (
                          <div className="admin-item-actions">
                            <button
                              type="button"
                              className="secondary small-button"
                              onClick={() => void adjustVariantInventory(adminForm.id, variant, 5)}
                            >
                              Restock +5
                            </button>
                            <button
                              type="button"
                              className="secondary small-button danger"
                              disabled={variant.stockQuantity < 1}
                              onClick={() => void adjustVariantInventory(adminForm.id, variant, -1)}
                            >
                              Correct -1
                            </button>
                          </div>
                        )}
                        <label className="checkbox-row">
                          <input
                            type="checkbox"
                            checked={variant.isActive}
                            onChange={(event) => setAdminForm(current => ({
                              ...current,
                              variants: current.variants.map((item, itemIndex) =>
                                itemIndex === index ? { ...item, isActive: event.target.checked } : item),
                            }))}
                          />
                          Variant available for sale
                        </label>
                        <button
                          type="button"
                          className="secondary small-button danger"
                          onClick={() => setAdminForm(current => ({
                            ...current,
                            variants: current.variants.filter((_, itemIndex) => itemIndex !== index),
                          }))}
                        >
                          Remove variant
                        </button>
                      </div>
                    ))}
                    <button
                      type="button"
                      className="secondary"
                      disabled={adminForm.variants.length >= 100}
                      onClick={() => setAdminForm(current => ({
                        ...current,
                        variants: [...current.variants, {
                          id: '',
                          name: '',
                          sku: '',
                          price: null,
                          discountPercentage: null,
                          stockQuantity: 0,
                          isActive: true,
                        }],
                      }))}
                    >
                      Add variant
                    </button>
                  </section>
                  <label>
                    Image URL
                    <input value={adminForm.imageUrl} onChange={(event) => setAdminForm({ ...adminForm, imageUrl: event.target.value })} />
                  </label>
                  {adminForm.id && (
                    <section className="admin-list" aria-label="Managed product images">
                      <h4>Managed images (Development only)</h4>
                      <input
                        type="file"
                        accept="image/jpeg,image/png,image/webp"
                        multiple
                        onChange={(event) => void handleProductImageUpload(event, adminForm.id)}
                      />
                      {(adminProducts.find(product => product.id === adminForm.id)?.images ?? []).map(image => (
                        <div className="admin-item" key={image.id}>
                          <img src={resolveApiAssetUrl(image.url)} alt={image.altText ?? ''} width="56" height="56" />
                          <span>Image {image.sortOrder + 1}</span>
                          <input
                            type="text"
                            maxLength={300}
                            aria-label={`Alternative text for image ${image.sortOrder + 1}`}
                            defaultValue={image.altText ?? ''}
                            onBlur={(event) => {
                              if (event.currentTarget.value !== (image.altText ?? '')) {
                                void updateProductImageAltText(adminForm.id, image, event.currentTarget.value);
                              }
                            }}
                          />
                          <button
                            type="button"
                            className="secondary small-button"
                            disabled={image.sortOrder === 0}
                            onClick={() => void moveProductImage(adminForm.id, image, -1)}
                          >
                            Move up
                          </button>
                          <button
                            type="button"
                            className="secondary small-button"
                            onClick={() => void moveProductImage(adminForm.id, image, 1)}
                          >
                            Move down
                          </button>
                          <button
                            type="button"
                            className="secondary small-button danger"
                            onClick={() => void deleteProductImage(adminForm.id, image.id)}
                          >
                            Delete
                          </button>
                        </div>
                      ))}
                    </section>
                  )}
                  <label>
                    Description
                    <textarea value={adminForm.description} onChange={(event) => setAdminForm({ ...adminForm, description: event.target.value })} />
                  </label>
                  <label>
                    Publication status
                    <select
                      value={adminForm.publicationStatus}
                      onChange={(event) => setAdminForm({
                        ...adminForm,
                        publicationStatus: event.target.value as PublicationStatus,
                      })}
                    >
                      <option value="Draft">Draft</option>
                      <option value="Published">Published</option>
                      <option value="Archived">Archived</option>
                    </select>
                  </label>
                  <label>
                    SEO title
                    <input
                      maxLength={70}
                      value={adminForm.seoTitle}
                      onChange={(event) => setAdminForm({ ...adminForm, seoTitle: event.target.value })}
                    />
                  </label>
                  <label>
                    SEO description
                    <textarea
                      maxLength={180}
                      value={adminForm.seoDescription}
                      onChange={(event) => setAdminForm({ ...adminForm, seoDescription: event.target.value })}
                    />
                  </label>
                  <p className="admin-form-hint">Card offers are promotional text only and are not validated or applied at checkout.</p>
                  <label className="checkbox-row">
                    <input
                      type="checkbox"
                      checked={adminForm.isFeatured}
                      onChange={(event) => setAdminForm({ ...adminForm, isFeatured: event.target.checked })}
                    />
                    Feature this product
                  </label>
                  <button type="submit" className="primary">
                    {adminForm.id ? 'Update product' : 'Create product'}
                  </button>
                </form>

                <div className="admin-stack">
                  <div className="admin-list" hidden={adminPage !== 'inventory'}>
                    <h4>Products and stock</h4>
                    {adminProducts.length === 0 ? (
                      <p className="empty-cart">No products available.</p>
                    ) : (
                      adminProducts.map((product) => (
                        <div className="admin-item" key={product.id}>
                          <div>
                            <strong>{product.name}</strong>
                            <span>
                              {getProductCategoryName(product.categoryId)} · {product.publicationStatus ?? 'Published'} · {product.stockStatus === 'in-stock' ? 'In stock' : 'Sold out'} ·{' '}
                              {product.currency} {getProductEffectivePrice(product).toFixed(2)}
                              {(product.discountPercentage ?? 0) > 0 ? ` (${product.discountPercentage}% off)` : ''}
                            </span>
                            <span>
                              Seller: {product.sellerName ?? 'MarketMate'} · Est. {product.estimatedDeliveryDays ?? 5} day(s)
                            </span>
                            {product.cardOffer && <span className="admin-card-offer">{product.cardOffer}</span>}
                          </div>
                          <div className="admin-item-actions">
                            <button
                              type="button"
                              className="secondary small-button"
                              onClick={() => setAdminForm({
                                id: product.id,
                                sku: product.sku ?? '',
                                name: product.name,
                                brand: product.brand ?? 'Unbranded',
                                slug: product.slug,
                                price: Number(product.price),
                                discountPercentage: Number(product.discountPercentage ?? 0),
                                cardOffer: product.cardOffer ?? '',
                                categoryId: product.categoryId ?? shopCategories[0].id,
                                stockQuantity: Number(product.stockQuantity ?? 0),
                                description: product.description ?? 'Updated catalog description',
                                imageUrl: product.imageUrl ?? '',
                                sellerName: product.sellerName ?? 'MarketMate',
                                sellerContactEmail: product.sellerContactEmail ?? '',
                                estimatedDeliveryDays: product.estimatedDeliveryDays ?? 5,
                                isFeatured: product.isFeatured ?? true,
                                publicationStatus: product.publicationStatus ?? 'Published',
                                seoTitle: product.seoTitle ?? '',
                                seoDescription: product.seoDescription ?? '',
                                variants: (product.variants ?? []).map(variant => ({
                                  id: variant.id,
                                  name: variant.name,
                                  sku: variant.sku,
                                  price: variant.price ?? null,
                                  discountPercentage: variant.discountPercentage ?? null,
                                  stockQuantity: variant.stockQuantity,
                                  isActive: variant.isActive,
                                })),
                              })}
                            >
                              Edit
                            </button>
                            {product.publicationStatus !== 'Published' && (
                              <button
                                type="button"
                                className="secondary small-button"
                                onClick={() => void apiRequest(`/api/v1/admin/products/${product.id}/publish`, { method: 'POST' })
                                  .then(async () => {
                                    await loadAdminProducts();
                                    await loadProducts();
                                  })
                                  .catch((error: unknown) => setAuthMessage(error instanceof Error ? error.message : 'Unable to publish product.'))}
                              >
                                Publish
                              </button>
                            )}
                            {product.variants?.some((variant) => variant.isActive) ? (
                              <small className="admin-variant-stock-note">
                                Adjust stock per active variant
                              </small>
                            ) : (
                              <>
                                <button
                                  type="button"
                                  className="secondary small-button"
                                  onClick={() => void handleInventoryAdjustment(product.id, 5)}
                                >
                                  +5
                                </button>
                                <button
                                  type="button"
                                  className="secondary small-button danger"
                                  onClick={() => void handleInventoryAdjustment(product.id, -3)}
                                >
                                  -3
                                </button>
                              </>
                            )}
                            <button
                              type="button"
                              className="secondary small-button danger"
                              onClick={() => void handleAdminDelete(product.id)}
                            >
                              Delete
                            </button>
                          </div>
                        </div>
                      ))
                    )}
                  </div>

                  <div className="admin-list" hidden={adminPage !== 'orders'}>
                    <h4>Order fulfillment</h4>
                    {adminOrders.length === 0 ? (
                      <p className="empty-cart">No orders yet.</p>
                    ) : (
                      adminOrders.map((order) => (
                        <div className="admin-item order-item" key={order.orderId}>
                          <div className="admin-order-summary">
                            <strong>{order.orderNumber}</strong>
                            <span>
                              {order.items.length} item(s) · Order status: {order.status} · {getPaymentMethodLabel(order.paymentMethod)}
                            </span>
                            {(order.shipments ?? []).length === 0 ? (
                              <span>No seller shipments recorded.</span>
                            ) : (
                              (order.shipments ?? []).map((shipment) => {
                                const fulfillment = adminFulfillmentForms[shipment.shipmentId] ?? {
                                  status: ['Paid', 'Confirmed'].includes(order.status) &&
                                    ['PendingPayment', 'Confirmed'].includes(shipment.status)
                                    ? 'Processing'
                                    : shipment.status,
                                  carrierName: shipment.carrierName ?? '',
                                  trackingNumber: shipment.trackingNumber ?? '',
                                  trackingUrl: shipment.trackingUrl ?? '',
                                  labelUrl: shipment.labelUrl ?? '',
                                  estimatedDeliveryDate: shipment.estimatedDeliveryAtUtc?.slice(0, 10) ?? '',
                                  description: '',
                                  location: '',
                                };
                                const updateFulfillment = (patch: Partial<AdminFulfillmentForm>) =>
                                  setAdminFulfillmentForms((current) => ({
                                    ...current,
                                    [shipment.shipmentId]: { ...fulfillment, ...patch },
                                  }));
                                return (
                                  <details className="fulfillment-editor" key={shipment.shipmentId}>
                                    <summary>
                                      {shipment.sellerName} · {shipment.status} · {shipment.items.length} item(s)
                                    </summary>
                                    <div className="shipment-split-items">
                                      {shipment.items.map((item) => {
                                        const canSplit = shipment.status === 'Processing' &&
                                          ['Paid', 'Confirmed', 'Processing'].includes(order.status) &&
                                          (item.quantity > 1 || shipment.items.length > 1);
                                        return (
                                          <div key={item.orderItemId}>
                                            <span>
                                              {item.productName}{item.variantName ? ` · ${item.variantName}` : ''} × {item.quantity}
                                            </span>
                                            {canSplit && (
                                              <button
                                                type="button"
                                                className="secondary small-button"
                                                disabled={savingShipmentId === shipment.shipmentId}
                                                onClick={() => void splitShipmentItem(order, shipment, item)}
                                              >
                                                Split 1 unit
                                              </button>
                                            )}
                                          </div>
                                        );
                                      })}
                                    </div>
                                    <form onSubmit={(event) => void saveShipmentFulfillment(event, order, shipment)}>
                                      <label>
                                        Shipment status
                                        <select value={fulfillment.status} onChange={(event) => updateFulfillment({ status: event.target.value })}>
                                          {[shipment.status, ...(shipment.status === 'Processing'
                                            ? ['Shipped']
                                            : shipment.status === 'Shipped'
                                              ? ['Delivered']
                                              : ['Paid', 'Confirmed'].includes(order.status) &&
                                                ['PendingPayment', 'Confirmed'].includes(shipment.status)
                                                ? ['Processing']
                                                : [])].map((status) => (
                                            <option value={status} key={status}>{status}</option>
                                          ))}
                                        </select>
                                      </label>
                                      <label>
                                        Carrier
                                        <input maxLength={100} value={fulfillment.carrierName} onChange={(event) => updateFulfillment({ carrierName: event.target.value })} />
                                      </label>
                                      <label>
                                        Tracking number
                                        <input maxLength={120} value={fulfillment.trackingNumber} onChange={(event) => updateFulfillment({ trackingNumber: event.target.value })} />
                                      </label>
                                      <label>
                                        HTTPS tracking URL
                                        <input type="url" value={fulfillment.trackingUrl} onChange={(event) => updateFulfillment({ trackingUrl: event.target.value })} placeholder="https://" />
                                      </label>
                                      <label>
                                        HTTPS shipment label URL
                                        <input type="url" value={fulfillment.labelUrl} onChange={(event) => updateFulfillment({ labelUrl: event.target.value })} placeholder="https://" />
                                      </label>
                                      <label>
                                        Estimated delivery
                                        <input type="date" value={fulfillment.estimatedDeliveryDate} onChange={(event) => updateFulfillment({ estimatedDeliveryDate: event.target.value })} />
                                      </label>
                                      <label>
                                        Update note
                                        <input maxLength={500} value={fulfillment.description} onChange={(event) => updateFulfillment({ description: event.target.value })} placeholder="Optional customer-facing update" />
                                      </label>
                                      <label>
                                        Shipment location
                                        <input maxLength={200} value={fulfillment.location} onChange={(event) => updateFulfillment({ location: event.target.value })} />
                                      </label>
                                      <button type="submit" className="secondary small-button" disabled={savingShipmentId === shipment.shipmentId}>
                                        {savingShipmentId === shipment.shipmentId ? 'Saving…' : 'Save shipment update'}
                                      </button>
                                    </form>
                                  </details>
                                );
                              })
                            )}
                          </div>
                          <div className="order-amount">{order.currency} {order.totalAmount.toFixed(2)}</div>
                        </div>
                      ))
                    )}
                  </div>

                  <div className="admin-list" hidden={adminPage !== 'payments'}>
                    <div className="section-header">
                      <div>
                        <h4>Payments and refunds</h4>
                        <p>Provider status, transaction history, refunds, and reconciliation</p>
                      </div>
                      <div className="admin-item-actions">
                        <button type="button" className="secondary small-button" onClick={() => void loadAdminPayments()}>
                          Refresh
                        </button>
                        <button
                          type="button"
                          className="secondary small-button"
                          onClick={() => void reconcileAdminPayments()}
                          disabled={isReconcilingPayments}
                        >
                          {isReconcilingPayments ? 'Reconciling…' : 'Reconcile Razorpay'}
                        </button>
                      </div>
                    </div>
                    {adminPaymentsError && <p className="order-history-error" role="alert">{adminPaymentsError}</p>}
                    {adminPaymentsMessage && <p className="auth-message" role="status">{adminPaymentsMessage}</p>}
                    {adminPayments.length === 0 ? (
                      <p className="empty-cart">No payment records yet.</p>
                    ) : (
                      adminPayments.map((payment) => {
                        const remaining = Math.max(0, payment.amount - payment.refundedAmount);
                        return (
                          <article className="admin-item" key={payment.paymentId}>
                            <div>
                              <strong>
                                {adminOrders.find((order) => order.orderId === payment.orderId)?.orderNumber ?? payment.orderId}
                                {' · '}{payment.provider} · {payment.status}
                              </strong>
                              <span>
                                {payment.currency} {payment.amount.toFixed(2)} · Refunded {payment.currency} {payment.refundedAmount.toFixed(2)}
                              </span>
                              {payment.failureDescription && <span>{payment.failureDescription}</span>}
                              {payment.transactions.length > 0 && (
                                <small>
                                  Transactions: {payment.transactions.map((transaction) =>
                                    `${transaction.type} ${transaction.status} ${transaction.currency} ${transaction.amount.toFixed(2)}`).join(' · ')}
                                </small>
                              )}
                              {payment.refunds.length > 0 && (
                                <small>
                                  Refunds: {payment.refunds.map((refund) =>
                                    `${refund.status} ${refund.currency} ${refund.amount.toFixed(2)} · ${refund.reason}`).join(' · ')}
                                </small>
                              )}
                            </div>
                            {['Captured', 'PartiallyRefunded', 'Disputed'].includes(payment.status) && remaining > 0 && (
                              refundForm.paymentId === payment.paymentId ? (
                                <form className="admin-form" onSubmit={(event) => void submitAdminRefund(event)}>
                                  <label>
                                    Refund amount
                                    <input
                                      type="number"
                                      min="0.01"
                                      max={remaining.toFixed(2)}
                                      step="0.01"
                                      required
                                      value={refundForm.amount}
                                      onChange={(event) => setRefundForm((current) => ({ ...current, amount: event.target.value }))}
                                    />
                                  </label>
                                  <label>
                                    Reason
                                    <input
                                      maxLength={500}
                                      required
                                      value={refundForm.reason}
                                      onChange={(event) => setRefundForm((current) => ({ ...current, reason: event.target.value }))}
                                    />
                                  </label>
                                  <button type="submit" className="secondary small-button" disabled={submittingRefundId === payment.paymentId}>
                                    {submittingRefundId === payment.paymentId ? 'Submitting…' : 'Submit refund'}
                                  </button>
                                  <button type="button" className="text-button" onClick={() => setRefundForm({ paymentId: '', amount: '', reason: '' })}>
                                    Cancel
                                  </button>
                                </form>
                              ) : (
                                <button
                                  type="button"
                                  className="secondary small-button"
                                  onClick={() => setRefundForm({
                                    paymentId: payment.paymentId,
                                    amount: remaining.toFixed(2),
                                    reason: '',
                                  })}
                                >
                                  Request refund
                                </button>
                              )
                            )}
                          </article>
                        );
                      })
                    )}
                  </div>

                  <div className="admin-list" hidden={adminPage !== 'security'}>
                    <div className="section-header">
                      <h4>Recent audit activity</h4>
                      <button type="button" className="secondary small-button" onClick={() => void downloadAdminSecurityCsv('audit-logs')}>
                        Export audit CSV
                      </button>
                    </div>
                    <form className="inline-form" onSubmit={(event) => { event.preventDefault(); void loadAdminAuditLogs(); }}>
                      <label>Action<input value={adminAuditFilters.action} onChange={(event) => setAdminAuditFilters((current) => ({ ...current, action: event.target.value }))} /></label>
                      <label>Entity type<input value={adminAuditFilters.entityType} onChange={(event) => setAdminAuditFilters((current) => ({ ...current, entityType: event.target.value }))} /></label>
                      <label>Actor email<input type="email" value={adminAuditFilters.actorEmail} onChange={(event) => setAdminAuditFilters((current) => ({ ...current, actorEmail: event.target.value }))} /></label>
                      <label>Entity ID<input value={adminAuditFilters.entityId} onChange={(event) => setAdminAuditFilters((current) => ({ ...current, entityId: event.target.value }))} /></label>
                      <label>From<input type="date" value={adminAuditFilters.from} onChange={(event) => setAdminAuditFilters((current) => ({ ...current, from: event.target.value }))} /></label>
                      <label>Through<input type="date" value={adminAuditFilters.to} onChange={(event) => setAdminAuditFilters((current) => ({ ...current, to: event.target.value }))} /></label>
                      <button type="submit" className="secondary small-button">Search audit</button>
                    </form>
                    {adminAuditError ? (
                      <p className="order-history-error" role="alert">{adminAuditError}</p>
                    ) : adminAuditLogs.length === 0 ? (
                      <p className="empty-cart">No audit activity yet.</p>
                    ) : (
                      adminAuditLogs.map((log) => (
                        <div className="admin-item audit-item" key={log.id}>
                          <div>
                            <strong>{log.action} · {log.entityType}</strong>
                            <span>{log.actorEmail} ({log.actorRole}) · {log.details} · Correlation {log.correlationId || 'unavailable'}</span>
                          </div>
                          <time dateTime={log.occurredAtUtc}>
                            {new Date(log.occurredAtUtc).toLocaleString()}
                          </time>
                        </div>
                      ))
                    )}
                  </div>

                  <div className="admin-list" hidden={adminPage !== 'security'}>
                    <div className="section-header">
                      <h4>Security events</h4>
                      <button type="button" className="secondary small-button" onClick={() => void downloadAdminSecurityCsv('security-events')}>
                        Export security CSV
                      </button>
                    </div>
                    <form className="inline-form" onSubmit={(event) => { event.preventDefault(); void loadAdminSecurityEvents(); }}>
                      <label>
                        Event type
                        <input
                          value={adminSecurityEventType}
                          onChange={(event) => setAdminSecurityEventType(event.target.value)}
                          placeholder="AuthenticationFailure"
                          maxLength={80}
                        />
                      </label>
                      <label>From<input type="date" value={adminSecurityDateRange.from} onChange={(event) => setAdminSecurityDateRange((current) => ({ ...current, from: event.target.value }))} /></label>
                      <label>Through<input type="date" value={adminSecurityDateRange.to} onChange={(event) => setAdminSecurityDateRange((current) => ({ ...current, to: event.target.value }))} /></label>
                      <button type="submit" className="secondary small-button">Search</button>
                    </form>
                    {adminSecurityError ? (
                      <p className="order-history-error" role="alert">{adminSecurityError}</p>
                    ) : adminSecurityEvents.length === 0 ? (
                      <p className="empty-cart">No security events matched.</p>
                    ) : (
                      adminSecurityEvents.map((item) => (
                        <div className="admin-item audit-item" key={item.id}>
                          <div>
                            <strong>{item.eventType} · {item.outcome}</strong>
                            <span>{item.details}{item.ipAddress ? ` · IP ${item.ipAddress}` : ''} · Correlation {item.correlationId || 'unavailable'}</span>
                          </div>
                          <time dateTime={item.occurredAtUtc}>{new Date(item.occurredAtUtc).toLocaleString()}</time>
                        </div>
                      ))
                    )}
                  </div>

                  <div className="admin-list" hidden={adminPage !== 'security'}>
                    <h4>Background job health</h4>
                    {adminBackgroundError ? (
                      <p className="order-history-error" role="alert">{adminBackgroundError}</p>
                    ) : adminBackgroundStatus ? (
                      <p className="empty-cart">
                        Notifications: {adminBackgroundStatus.pendingNotifications} pending, {adminBackgroundStatus.processingNotifications} processing, {adminBackgroundStatus.failedNotifications} failed.
                        {' '}Outbox: {adminBackgroundStatus.unprocessedOutboxMessages} unprocessed.
                        {' '}Payment reconciliation schedule: {adminBackgroundStatus.paymentReconciliationScheduled
                          ? `enabled every ${adminBackgroundStatus.paymentReconciliationIntervalMinutes} minutes`
                          : 'disabled'}.
                        {' '}Last payment reconciliation: {adminBackgroundStatus.lastPaymentReconciliationStatus ?? 'not run'}
                        {adminBackgroundStatus.lastPaymentReconciliationAtUtc
                          ? ` at ${new Date(adminBackgroundStatus.lastPaymentReconciliationAtUtc).toLocaleString()}`
                          : ''}.
                      </p>
                    ) : (
                      <p className="empty-cart">Loading background job health...</p>
                    )}
                  </div>
                </div>
              </div>
            </section>
          )}

          <section className="catalog-panel" id="catalog">
            <div className="section-header">
              <div>
                <p className="eyebrow">Catalog</p>
                <h3>{searchTerm ? 'Search results' : 'Featured products'}</h3>
              </div>
              <a href="#catalog">View all products</a>
            </div>

            <div className="catalog-toolbar">
              <span className="catalog-count">{products.length} items on this page</span>
              <div className="view-switch" role="group" aria-label="Product view">
                <button
                  type="button"
                  className={catalogView === 'grid' ? 'active' : ''}
                  aria-pressed={catalogView === 'grid'}
                  onClick={() => setCatalogView('grid')}
                >
                  Grid
                </button>
                <button
                  type="button"
                  className={catalogView === 'list' ? 'active' : ''}
                  aria-pressed={catalogView === 'list'}
                  onClick={() => setCatalogView('list')}
                >
                  List
                </button>
              </div>
              <select
                value={sortBy}
                onChange={(event) => {
                  const nextSort = event.target.value as 'featured' | 'price_asc' | 'price_desc' | 'name_asc';
                  setSortBy(nextSort);
                  setPage(1);
                }}
                aria-label="Sort products"
              >
                <option value="featured">Featured</option>
                <option value="price_asc">Price: Low to high</option>
                <option value="price_desc">Price: High to low</option>
                <option value="name_asc">Name A-Z</option>
              </select>
              <button
                type="button"
                className="secondary"
                onClick={() => {
                  setSearchTerm('');
                  setSortBy('featured');
                  setPriceFilter('all');
                  setMinimumPrice('');
                  setMaximumPrice('');
                  setInStockOnly(false);
                  setSelectedBrand('');
                  setMinimumRating('');
                  setMinimumDiscount('');
                  setSelectedCategoryId('');
                  setPage(1);
                }}
              >
                Reset filters
              </button>
            </div>
            {(searchTerm || priceFilter !== 'all' || minimumPrice || maximumPrice || selectedBrand ||
              minimumRating || minimumDiscount || selectedCategoryId || inStockOnly || sortBy !== 'featured') && (
              <div className="active-filter-row" aria-label="Active catalog filters">
                {searchTerm && (
                  <button type="button" onClick={() => { setSearchTerm(''); setPage(1); }}>
                    Search: {searchTerm} <span aria-hidden="true">×</span>
                  </button>
                )}
                {priceFilter !== 'all' && (
                  <button type="button" onClick={() => { setPriceFilter('all'); setPage(1); }}>
                    {priceFilter === 'under-100' ? 'Under $100' : priceFilter === 'over-300' ? 'Over $300' : '$100-$300'}
                    <span aria-hidden="true">×</span>
                  </button>
                )}
                {minimumPrice && (
                  <button type="button" onClick={() => { setMinimumPrice(''); setPage(1); }}>
                    Min ${minimumPrice} <span aria-hidden="true">×</span>
                  </button>
                )}
                {maximumPrice && (
                  <button type="button" onClick={() => { setMaximumPrice(''); setPage(1); }}>
                    Max ${maximumPrice} <span aria-hidden="true">×</span>
                  </button>
                )}
                {selectedBrand && (
                  <button type="button" onClick={() => { setSelectedBrand(''); setPage(1); }}>
                    Brand: {selectedBrand} <span aria-hidden="true">×</span>
                  </button>
                )}
                {minimumRating && (
                  <button type="button" onClick={() => { setMinimumRating(''); setPage(1); }}>
                    {minimumRating}+ stars <span aria-hidden="true">×</span>
                  </button>
                )}
                {minimumDiscount && (
                  <button type="button" onClick={() => { setMinimumDiscount(''); setPage(1); }}>
                    {minimumDiscount}%+ off <span aria-hidden="true">×</span>
                  </button>
                )}
                {selectedCategoryId && (
                  <button type="button" onClick={() => { setSelectedCategoryId(''); setPage(1); }}>
                    {getProductCategoryName(selectedCategoryId)} <span aria-hidden="true">×</span>
                  </button>
                )}
                {inStockOnly && (
                  <button type="button" onClick={() => { setInStockOnly(false); setPage(1); }}>
                    In stock <span aria-hidden="true">×</span>
                  </button>
                )}
                {sortBy !== 'featured' && (
                  <button type="button" onClick={() => { setSortBy('featured'); setPage(1); }}>
                    Sorted <span aria-hidden="true">×</span>
                  </button>
                )}
              </div>
            )}

            <div className="catalog-results-layout">
              <aside className="filter-panel" aria-label="Product filters">
                <h4>Filter results</h4>
                {catalogError && <p className="filter-error" role="alert">{catalogError}</p>}
                <label>
                  Effective price
                  <select value={priceFilter} onChange={(event) => {
                    setPriceFilter(event.target.value);
                    setMinimumPrice('');
                    setMaximumPrice('');
                    setPage(1);
                  }}>
                    <option value="all">Any price</option>
                    <option value="under-100">Under $100</option>
                    <option value="100-300">$100 to $300</option>
                    <option value="over-300">Over $300</option>
                  </select>
                </label>
                <div className="filter-price-range">
                  <label>
                    Min price
                    <input
                      type="number"
                      min="0"
                      step="0.01"
                      value={minimumPrice}
                      onChange={(event) => {
                        setMinimumPrice(event.target.value);
                        setPriceFilter('all');
                        setPage(1);
                      }}
                      placeholder="No minimum"
                    />
                  </label>
                  <label>
                    Max price
                    <input
                      type="number"
                      min="0"
                      step="0.01"
                      value={maximumPrice}
                      onChange={(event) => {
                        setMaximumPrice(event.target.value);
                        setPriceFilter('all');
                        setPage(1);
                      }}
                      placeholder="No maximum"
                    />
                  </label>
                </div>
                <label>
                  Brand
                  <select value={selectedBrand} onChange={(event) => {
                    setSelectedBrand(event.target.value);
                    setPage(1);
                  }}>
                    <option value="">All brands</option>
                    {catalogBrands.map((brand) => <option value={brand} key={brand}>{brand}</option>)}
                  </select>
                </label>
                <label>
                  Minimum rating
                  <select value={minimumRating} onChange={(event) => {
                    setMinimumRating(event.target.value);
                    setPage(1);
                  }}>
                    <option value="">Any rating</option>
                    {[4, 3, 2, 1].map((rating) => (
                      <option value={rating} key={rating}>{rating} stars & up</option>
                    ))}
                  </select>
                </label>
                <label>
                  Minimum discount
                  <select value={minimumDiscount} onChange={(event) => {
                    setMinimumDiscount(event.target.value);
                    setPage(1);
                  }}>
                    <option value="">Any discount</option>
                    {[10, 20, 30, 50].map((discount) => (
                      <option value={discount} key={discount}>{discount}% off or more</option>
                    ))}
                  </select>
                </label>
                <label>
                  Category
                  <select value={selectedCategoryId} onChange={(event) => {
                    setSelectedCategoryId(event.target.value);
                    setPage(1);
                  }}>
                    <option value="">All categories</option>
                    {shopCategories.map((category) => (
                      <option value={category.id} key={category.id}>{category.title}</option>
                    ))}
                  </select>
                </label>
                <label className="filter-check">
                  <input
                    type="checkbox"
                    checked={inStockOnly}
                    onChange={(event) => {
                      setInStockOnly(event.target.checked);
                      setPage(1);
                    }}
                  />
                  In stock only
                </label>
                {catalogFilterError && <p className="filter-error" role="alert">{catalogFilterError}</p>}
                <p>{visibleProducts.length} products on this page</p>
              </aside>

              <div className="catalog-results">
            {selectedProduct && (
              <article className="product-detail">
                <img
                  src={resolveApiAssetUrl(selectedProductImages[selectedProductImageIndex]?.url ?? selectedProduct.imageUrl)}
                  alt={selectedProductImages[selectedProductImageIndex]?.altText ?? selectedProduct.name}
                />
                <div className="product-detail-copy">
                  <p className="eyebrow">Product detail</p>
                  <h4>{selectedProduct.name}</h4>
                  {selectedProductImages.length > 1 && (
                    <div className="product-image-thumbnails" aria-label="Product images">
                      {selectedProductImages.map((image, index) => (
                        <button
                          type="button"
                          key={image.id}
                          className={index === selectedProductImageIndex ? 'active' : ''}
                          onClick={() => setSelectedProductImageIndex(index)}
                          aria-label={`View product image ${index + 1}`}
                        >
                          <img src={resolveApiAssetUrl(image.url)} alt={image.altText ?? ''} />
                        </button>
                      ))}
                    </div>
                  )}
                  {(selectedProduct.variants?.some(variant => variant.isActive)) && (
                    <label className="variant-selector">
                      Choose an option
                      <select
                        value={selectedProductVariantId}
                        onChange={(event) => setSelectedProductVariantId(event.target.value)}
                        required
                      >
                        {selectedProduct.variants?.filter(variant => variant.isActive).map(variant => (
                          <option key={variant.id} value={variant.id} disabled={variant.stockQuantity < 1}>
                            {variant.name} · {variant.stockQuantity > 0
                              ? `${variant.stockQuantity} available`
                              : 'Sold out'}
                          </option>
                        ))}
                      </select>
                    </label>
                  )}
                  <p className="product-price">
                    {selectedProduct.currency} {getProductEffectivePrice(selectedProduct, selectedProductVariant).toFixed(2)}
                    {(selectedProductVariant?.discountPercentage ?? selectedProduct.discountPercentage ?? 0) > 0 && (
                      <span className="original-price">
                        {selectedProduct.currency} {(selectedProductVariant?.price ?? selectedProduct.price).toFixed(2)}
                      </span>
                    )}
                  </p>
                  <span className="product-category">{getProductCategoryName(selectedProduct.categoryId)}</span>
                  {(selectedProductVariant?.discountPercentage ?? selectedProduct.discountPercentage ?? 0) > 0 && (
                    <span className="discount-label">
                      {selectedProductVariant?.discountPercentage ?? selectedProduct.discountPercentage}% off
                    </span>
                  )}
                  {selectedProduct.cardOffer && <p className="card-offer">{selectedProduct.cardOffer}</p>}
                  <p className="seller-detail">
                    Sold by <strong>{selectedProduct.sellerName ?? 'MarketMate'}</strong>
                    {selectedProduct.sellerContactEmail && <> · <a href={`mailto:${selectedProduct.sellerContactEmail}`}>{selectedProduct.sellerContactEmail}</a></>}
                  </p>
                  <p className="seller-delivery-estimate">
                    Estimated delivery: about {selectedProduct.estimatedDeliveryDays ?? 5} days after order placement.
                  </p>
                  <span className={`stock ${selectedProduct.stockStatus}`}>
                    {selectedProductVariant
                      ? selectedProductVariant.stockQuantity > 0 ? 'In stock' : 'Sold out'
                      : selectedProduct.stockStatus === 'in-stock' ? 'In stock' : 'Sold out'}
                  </span>
                  <p className="product-description">{selectedProduct.description || 'Thoughtful design for modern spaces and everyday rituals.'}</p>
                  <div className="detail-metadata">
                    <span>SKU: {selectedProductVariant?.sku ?? selectedProduct.sku ?? 'N/A'}</span>
                    <span>Stock: {selectedProductVariant?.stockQuantity ?? selectedProduct.stockQuantity ?? 0}</span>
                  </div>
                  <section className="review-panel" aria-label="Product reviews">
                    <div className="review-panel-heading">
                      <h5>Customer reviews</h5>
                      <span className="verified-review-note">Verified purchases</span>
                    </div>
                    {(reviews[selectedProduct.id]?.totalReviews ?? 0) > 0 ? (
                      <>
                        <p className="review-summary">
                          {'★'.repeat(Math.round(
                            reviews[selectedProduct.id]?.averageRating ?? 0,
                          ))}
                          <span>
                            {(reviews[selectedProduct.id]?.averageRating ?? 0).toFixed(1)} ·{' '}
                            {reviews[selectedProduct.id]?.totalReviews} review(s)
                          </span>
                        </p>
                        {(reviews[selectedProduct.id]?.items ?? []).map((review) => (
                          <article className="review-entry" key={review.id}>
                            <div className="review-entry-header">
                              <strong>{'★'.repeat(review.rating)}{'☆'.repeat(5 - review.rating)}</strong>
                              <span>{review.verifiedPurchase ? 'Verified purchase' : 'Customer review'}</span>
                            </div>
                            <h6>{review.title}</h6>
                            <p>{review.comment}</p>
                            <small>
                              {review.customerName} · {formatOrderDate(review.createdAtUtc, { year: 'numeric', month: 'short', day: 'numeric' })}
                            </small>
                          </article>
                        ))}
                      </>
                    ) : (
                      <p className="review-empty">
                        {reviewError ? 'Reviews are temporarily unavailable.' : 'No verified customer reviews yet.'}
                      </p>
                    )}
                    {reviewError && <p className="review-error" role="alert">{reviewError}</p>}
                    {loggedInUser?.role === 'Customer' ? (
                      <form className="review-form" onSubmit={(event) => void submitReview(event)}>
                        <label>
                          Your rating
                          <select
                            value={reviewRating}
                            onChange={(event) => setReviewRating(Number(event.target.value))}
                            aria-label="Your rating"
                          >
                            {[5, 4, 3, 2, 1].map((rating) => (
                              <option value={rating} key={rating}>{rating} stars</option>
                            ))}
                          </select>
                        </label>
                        <input
                          value={reviewTitle}
                          onChange={(event) => setReviewTitle(event.target.value)}
                          placeholder="Review title"
                          aria-label="Review title"
                          maxLength={120}
                          required
                        />
                        <textarea
                          value={reviewText}
                          onChange={(event) => setReviewText(event.target.value)}
                          placeholder="Share what you thought about this product"
                          aria-label="Review text"
                          maxLength={2000}
                          required
                        />
                        <small>Only customers with a delivered order containing this item can submit one review.</small>
                        <button type="submit" className="secondary" disabled={isSubmittingReview}>
                          {isSubmittingReview ? 'Submitting…' : 'Submit verified review'}
                        </button>
                      </form>
                    ) : (
                      <div className="review-sign-in">
                        <p>Sign in with a customer account and have a delivered order to leave a verified review.</p>
                        <button
                          type="button"
                          className="secondary"
                          onClick={() => setShowAuth(true)}
                        >
                          Sign in to review
                        </button>
                      </div>
                    )}
                  </section>
                  <div className="cta-row compact">
                    <button
                      type="button"
                      className="primary"
                      onClick={() => addToCart(selectedProduct, selectedProductVariant?.id)}
                      disabled={selectedProduct.variants?.some(variant => variant.isActive)
                        ? !selectedProductVariant || selectedProductVariant.stockQuantity < 1
                        : selectedProduct.stockStatus === 'out-of-stock'}
                    >
                      Add to cart
                    </button>
                    <button type="button" className="secondary" onClick={() => setSelectedProduct(null)}>
                      Hide details
                    </button>
                  </div>
                </div>
              </article>
            )}

            <div className={`product-grid ${catalogView === 'list' ? 'list-view' : ''}`}>
              {visibleProducts.map((product) => (
                <article className="product-card" key={product.id}>
                  <div className="product-image-wrap">
                    <img
                      src={resolveApiAssetUrl(product.images?.[0]?.url ?? product.imageUrl)}
                      alt={product.images?.[0]?.altText ?? product.name}
                    />
                    {(product.discountPercentage ?? 0) > 0 && (
                      <span className="discount-badge">{product.discountPercentage}% OFF</span>
                    )}
                    {(product.stockQuantity ?? 0) > 0 && (product.stockQuantity ?? 0) <= 5 && (
                      <span className="low-stock-badge">Only {product.stockQuantity} left</span>
                    )}
                    <button
                      type="button"
                      className={`wishlist-button ${wishlist.includes(product.id) ? 'selected' : ''}`}
                      onClick={() => toggleWishlist(product)}
                      aria-label={wishlist.includes(product.id) ? `Remove ${product.name} from wishlist` : `Add ${product.name} to wishlist`}
                    >
                      {wishlist.includes(product.id) ? '♥' : '♡'}
                    </button>
                  </div>
                  <div className="product-meta">
                    <span className="product-category">{product.brand || 'Unbranded'} · {getProductCategoryName(product.categoryId)}</span>
                    <div className="product-name-row">
                      <h4>{product.name}</h4>
                      <span className={`stock ${product.stockStatus}`}>
                        {product.stockStatus === 'in-stock' ? 'In stock' : 'Sold out'}
                      </span>
                    </div>
                    <p className="product-price">
                      {product.currency} {getProductEffectivePrice(product).toFixed(2)}
                      {(product.discountPercentage ?? 0) > 0 && (
                        <span className="original-price">{product.currency} {product.price.toFixed(2)}</span>
                      )}
                    </p>
                    {product.cardOffer && <p className="card-offer">{product.cardOffer}</p>}
                    <p className="product-rating">
                      {(product.reviewCount ?? 0) > 0
                        ? `${'★'.repeat(Math.round(product.averageRating ?? 0))} · ${(product.averageRating ?? 0).toFixed(1)} (${product.reviewCount} reviews)`
                        : 'No reviews yet'}
                    </p>
                    <div className="card-actions">
                      <button
                        type="button"
                        className="secondary card-button"
                        onClick={() => void openProductDetails(product)}
                      >
                        Details
                      </button>
                      <button
                        type="button"
                        className={`secondary compare-button ${compareList.some((item) => item.id === product.id) ? 'selected' : ''}`}
                        onClick={() => toggleCompare(product)}
                      >
                        {compareList.some((item) => item.id === product.id) ? 'Compared' : 'Compare'}
                      </button>
                      <button
                        type="button"
                        className="secondary card-button"
                        onClick={() => void shareProduct(product)}
                      >
                        Share
                      </button>
                      <button
                        type="button"
                        className="primary card-button"
                        onClick={() => void addProductFromCard(product)}
                        disabled={product.stockStatus === 'out-of-stock'}
                      >
                        {product.stockStatus === 'in-stock' ? 'Add to cart' : 'Unavailable'}
                      </button>
                    </div>
                  </div>
                </article>
              ))}
              {visibleProducts.length === 0 && (
                <div className="empty-results">
                  <strong>No products match these filters</strong>
                  <p>Clear your filters or try a broader search.</p>
                  <button
                    type="button"
                    className="secondary"
                    onClick={() => {
                      setSearchTerm('');
                      setSortBy('featured');
                      setPriceFilter('all');
                      setMinimumPrice('');
                      setMaximumPrice('');
                      setInStockOnly(false);
                      setSelectedBrand('');
                      setMinimumRating('');
                      setMinimumDiscount('');
                      setSelectedCategoryId('');
                      setPage(1);
                    }}
                  >
                    Clear all filters
                  </button>
                </div>
              )}
            </div>

            <div className="pagination-row">
              <button type="button" className="secondary" onClick={() => setPage((current) => Math.max(1, current - 1))} disabled={page === 1}>
                Previous
              </button>
              <span>Page {page}</span>
              <button
                type="button"
                className="secondary"
                onClick={() => setPage((current) => current + 1)}
                disabled={products.length < 12}
              >
                Next
              </button>
            </div>
              </div>
            </div>
          </section>
          {recentlyViewed.length > 0 && (
            <section className="recently-viewed" aria-labelledby="recently-viewed-title">
              <div className="section-header">
                <div>
                  <p className="eyebrow">Pick up where you left off</p>
                  <h3 id="recently-viewed-title">Recently viewed</h3>
                </div>
                <button
                  type="button"
                  className="secondary small-button"
                  onClick={() => {
                    setRecentlyViewed([]);
                    try {
                      localStorage.removeItem('marketmate-recently-viewed');
                    } catch {
                      // Clearing session state is sufficient if browser storage is unavailable.
                    }
                  }}
                >
                  Clear
                </button>
              </div>
              <div className="recently-viewed-grid">
                {recentlyViewed.map((product) => (
                  <button
                    type="button"
                    className="recently-viewed-card"
                    key={product.id}
                    onClick={() => void openProductDetails(product)}
                  >
                    {product.imageUrl && <img src={resolveApiAssetUrl(product.imageUrl)} alt="" />}
                    <span>
                      <strong>{product.name}</strong>
                      <small>{product.currency} {getProductEffectivePrice(product).toFixed(2)}</small>
                    </span>
                  </button>
                ))}
              </div>
            </section>
          )}
          <section className="shopping-tools" id="saved" aria-label="Saved products and comparison">
              <div className="saved-products">
                <div className="saved-heading">
                  <div>
                    <p className="eyebrow">Your shortlist</p>
                    <h3>Saved for later <span>{wishlist.length}</span></h3>
                  </div>
                  <a href="#catalog" onClick={(event) => { event.preventDefault(); navigateStorefront('catalog'); }}>Continue shopping</a>
                </div>
                {wishlist.length > 0 ? (
                  <div className="saved-product-list">
                    {Object.values(savedProducts).map((product) => (
                      <div className="saved-product" key={product.id}>
                        {product.imageUrl && (
                          <img src={resolveApiAssetUrl(product.imageUrl)} alt="" width="56" height="56" />
                        )}
                        <span>{product.name}</span>
                        <strong>{product.currency} {getProductEffectivePrice(product).toFixed(2)}</strong>
                        <button
                          type="button"
                          className="secondary small-button"
                          disabled={!product.isAvailable || product.stockStatus === 'out-of-stock'}
                          onClick={() => void addProductFromCard(product)}
                        >
                          {!product.isAvailable
                            ? 'Unavailable'
                            : product.stockStatus === 'out-of-stock'
                              ? 'Out of stock'
                              : product.variants?.some((variant) => variant.isActive)
                                ? 'Choose options'
                                : 'Add to cart'}
                        </button>
                        <button type="button" className="secondary small-button" onClick={() => toggleWishlist(product)}>
                          Remove
                        </button>
                      </div>
                    ))}
                  </div>
                ) : (
                  <p className="saved-empty">Your wishlist is empty. Tap the heart on a product to save it here.</p>
                )}
              </div>
              {compareList.length > 0 && (
                <div className="compare-panel">
                  <div className="compare-heading">
                    <h3>Compare products <span>{compareList.length}/3</span></h3>
                    <button type="button" className="secondary small-button" onClick={() => setCompareList([])}>
                      Clear
                    </button>
                  </div>
                  {compareNotice && <p className="compare-notice" role="status">{compareNotice}</p>}
                  <div className="compare-grid">
                    {compareList.map((product) => (
                      <article className="compare-item" key={product.id}>
                        <strong>{product.name}</strong>
                        <span>{product.currency} {getProductEffectivePrice(product).toFixed(2)}</span>
                        <span>{product.stockStatus === 'in-stock' ? 'In stock' : 'Sold out'}</span>
                        <button type="button" className="secondary small-button" onClick={() => toggleCompare(product)}>
                          Remove
                        </button>
                      </article>
                    ))}
                  </div>
                </div>
              )}
          </section>
        </section>

        <aside className="cart-panel" id="cart">
          {checkoutStep === 'confirmation' && placedOrder ? (
            <section className="checkout-confirmation" aria-live="polite">
              <span className="confirmation-icon" aria-hidden="true">✓</span>
              <p className="eyebrow">Order placed</p>
              <h3>Thank you for your order</h3>
              <p>
                {placedOrder.paymentMethod?.toLowerCase() === 'cashondelivery'
                  ? 'Your order is confirmed. Payment is due when it is delivered.'
                  : placedOrder.status === 'Paid'
                    ? 'Your payment is confirmed and your order is being prepared.'
                    : 'Your order is reserved. Complete online payment to confirm it.'}
              </p>
              {paymentMessage && <p className="payment-environment-note" role="status">{paymentMessage}</p>}
              <div className="confirmation-receipt">
                <div><span>Order number</span><strong>{placedOrder.orderNumber}</strong></div>
                <div><span>Status</span><strong>{placedOrder.status}</strong></div>
                <div><span>Delivery method</span><strong>{placedOrder.shippingMethod ?? 'Standard'}</strong></div>
                <div><span>Payment method</span><strong>{getPaymentMethodLabel(placedOrder.paymentMethod)}</strong></div>
                <div><span>Payment provider</span><strong>{placedOrder.paymentProvider ?? 'Pay on delivery'}</strong></div>
                {placedOrder.estimatedDeliveryAtUtc && (
                  <div>
                    <span>Estimated delivery</span>
                    <strong>{formatOrderDate(placedOrder.estimatedDeliveryAtUtc, { year: 'numeric', month: 'long', day: 'numeric' })}</strong>
                  </div>
                )}
                <div><span>Total</span><strong>{placedOrder.currency} {placedOrder.totalAmount.toFixed(2)}</strong></div>
                <div><span>Confirmation sent to</span><strong>{placedOrder.email}</strong></div>
              </div>
              {placedOrder.paymentMethod?.toLowerCase() === 'razorpay' &&
                placedOrder.status !== 'Paid' &&
                placedOrder.status !== 'Cancelled' && (
                  <button
                    type="button"
                    className="primary checkout-button"
                    onClick={() => void retryOnlinePayment()}
                    disabled={isSubmittingOrder}
                  >
                    {isSubmittingOrder ? 'Starting payment…' : 'Continue to secure payment'}
                  </button>
                )}
              <button
                type="button"
                className="primary checkout-button"
                onClick={() => {
                  setCheckoutStep('cart');
                  setPlacedOrder(null);
                  setPaymentMessage(null);
                  scrollToSection('catalog');
                }}
              >
                Continue shopping
              </button>
              <button type="button" className="secondary checkout-button" onClick={() => scrollToSection('orders')}>
                View order history
              </button>
              <button type="button" className="secondary checkout-button" onClick={() => window.print()}>
                Print receipt
              </button>
            </section>
          ) : (
            <>
              <div className="cart-header">
                <div>
                  <p className="eyebrow">{checkoutStep === 'cart' ? 'Your bag' : 'Checkout'}</p>
                  <h3>{checkoutStep === 'cart' ? `${itemCount} items` : 'Complete your order'}</h3>
                </div>
                <div className="cart-header-actions">
                  {checkoutStep === 'cart' && (cart?.items.length ?? 0) > 0 && (
                    <button type="button" className="text-button" onClick={() => void clearCart()}>
                      Clear bag
                    </button>
                  )}
                  <span className="cart-total">{cart?.currency ?? 'USD'} {((cart?.totalAmount ?? 0)).toFixed(2)}</span>
                </div>
              </div>

              {!loggedInUser && checkoutStep === 'cart' && (
                <p className="guest-bag-note"><span aria-hidden="true">✓</span> Guest bag · Sign-in is not required to shop</p>
              )}

              <ol className="checkout-steps" aria-label="Checkout progress">
                {[
                  { key: 'cart', label: 'Bag' },
                  { key: 'delivery', label: 'Delivery' },
                  { key: 'payment', label: 'Payment' },
                ].map((step, index) => {
                  const activeIndex = checkoutStep === 'cart' ? 0 : checkoutStep === 'delivery' ? 1 : 2;
                  return (
                    <li className={index <= activeIndex ? 'active' : ''} key={step.key}>
                      <span>{index + 1}</span>
                      <small>{step.label}</small>
                    </li>
                  );
                })}
              </ol>

              {checkoutStep === 'cart' && (
                <>
                  {cart?.items.length ? (
                    <ul className="cart-items">
                      {cart.items.map((item) => (
                        <li key={item.id}>
                          <div className="bag-item-details">
                            <strong>{item.productName}{item.variantName ? ` · ${item.variantName}` : ''}</strong>
                            <span>{item.currency} {item.unitPrice.toFixed(2)} each</span>
                            <div className="quantity-control" aria-label={`Quantity for ${item.productName}`}>
                              <button
                                type="button"
                                aria-label={`Decrease ${item.productName} quantity`}
                                onClick={() => void updateCartItemQuantity(item, item.quantity - 1)}
                              >
                                −
                              </button>
                              <span aria-live="polite">{item.quantity}</span>
                              <button
                                type="button"
                                aria-label={`Increase ${item.productName} quantity`}
                                onClick={() => void updateCartItemQuantity(item, item.quantity + 1)}
                              >
                                +
                              </button>
                            </div>
                          </div>
                          <div className="bag-item-side">
                            <strong>{item.currency} {(item.unitPrice * item.quantity).toFixed(2)}</strong>
                            <button
                              type="button"
                              className="remove-bag-item"
                              onClick={() => void removeCartItem(item)}
                            >
                              Remove
                            </button>
                          </div>
                        </li>
                      ))}
                    </ul>
                  ) : (
                    <div className="empty-bag">
                      <span aria-hidden="true">▱</span>
                      <strong>Your bag is waiting</strong>
                      <p>Explore the collection and add something you love.</p>
                      <button type="button" className="secondary" onClick={() => scrollToSection('catalog')}>
                        Explore products
                      </button>
                    </div>
                  )}

                  {checkoutMessage && <p className="checkout-message" role="alert">{checkoutMessage}</p>}
                  <button
                    type="button"
                    className="primary checkout-button"
                    onClick={() => {
                      setCheckoutMessage(null);
                      setCheckoutStep('delivery');
                    }}
                    disabled={!cart || cart.items.length === 0}
                  >
                    Continue to delivery
                  </button>
                  <p className="secure-note">
                    {loggedInUser ? 'You can review your order before placing it.' : 'No account needed. Add delivery details to continue.'}
                  </p>
                </>
              )}

              {checkoutStep === 'delivery' && (
                <form
                  className="checkout-form"
                  onSubmit={(event) => {
                    event.preventDefault();
                    setCheckoutMessage(null);
                    void handleReviewCheckout();
                  }}
                >
                  <div className="checkout-step-heading">
                    <h4>Delivery details</h4>
                    <p>{loggedInUser?.role === 'Customer' ? 'Choose a saved delivery address.' : 'Where should we send your order?'}</p>
                  </div>
                  <label>
                    Email for order updates
                    <input
                      type="email"
                      required
                      autoComplete="email"
                      value={deliveryForm.email}
                      onChange={(event) => setDeliveryForm({ ...deliveryForm, email: event.target.value })}
                    />
                  </label>
                  {loggedInUser?.role === 'Customer' ? (
                    <div className="saved-address-picker">
                      {addressError && <p className="checkout-message" role="alert">{addressError}</p>}
                      {customerAddresses.length ? (
                        <>
                          <label>
                            Saved delivery address
                            <select
                              value={selectedAddressId}
                              onChange={(event) => {
                                setSelectedAddressId(event.target.value);
                                setTermsAccepted(false);
                              }}
                              required
                            >
                              {customerAddresses.map((address) => (
                                <option value={address.id} key={address.id}>
                                  {address.label}{address.isDefault ? ' · Default' : ''} — {address.city}, {address.countryCode}
                                </option>
                              ))}
                            </select>
                          </label>
                          {customerAddresses.find((address) => address.id === selectedAddressId) && (() => {
                            const address = customerAddresses.find((item) => item.id === selectedAddressId)!;
                            return (
                              <div className="saved-address-summary">
                                <strong>{address.recipientName} · {address.phone}</strong>
                                <span>{[address.line1, address.line2, address.city, address.stateOrRegion, address.postalCode, address.countryCode].filter(Boolean).join(', ')}</span>
                                <small>Currency preference: {address.currencyPreference}. Prices remain in the product/order currency.</small>
                              </div>
                            );
                          })()}
                        </>
                      ) : (
                        <div className="saved-address-summary">
                          <strong>No saved delivery addresses</strong>
                          <span>Add an address in your account before placing this order.</span>
                          <button type="button" className="order-link" onClick={() => navigateCustomerPage('addresses')}>
                            Manage addresses
                          </button>
                        </div>
                      )}
                    </div>
                  ) : (
                    <>
                  <label>
                    Full name
                    <input
                      required
                      autoComplete="name"
                      value={deliveryForm.fullName}
                      onChange={(event) => setDeliveryForm({ ...deliveryForm, fullName: event.target.value })}
                    />
                  </label>
                  <label>
                    Phone number
                    <input
                      type="tel"
                      required
                      autoComplete="tel"
                      value={deliveryForm.phone}
                      onChange={(event) => setDeliveryForm({ ...deliveryForm, phone: event.target.value })}
                    />
                  </label>
                  <label>
                    Street address
                    <textarea
                      required
                      autoComplete="street-address"
                      value={deliveryForm.address}
                      onChange={(event) => setDeliveryForm({ ...deliveryForm, address: event.target.value })}
                    />
                  </label>
                  <div className="checkout-form-row">
                    <label>
                      City
                      <input
                        required
                        autoComplete="address-level2"
                        value={deliveryForm.city}
                        onChange={(event) => setDeliveryForm({ ...deliveryForm, city: event.target.value })}
                      />
                    </label>
                    <label>
                      Postal code
                      <input
                        required
                        autoComplete="postal-code"
                        value={deliveryForm.postalCode}
                        onChange={(event) => setDeliveryForm({ ...deliveryForm, postalCode: event.target.value })}
                      />
                    </label>
                  </div>
                  <label>
                    Destination country code
                    <input
                      required
                      minLength={2}
                      maxLength={2}
                      pattern="[A-Za-z]{2}"
                      autoComplete="country"
                      value={deliveryForm.countryCode}
                      onChange={(event) => {
                        setDeliveryForm({ ...deliveryForm, countryCode: event.target.value.toUpperCase() });
                        setPricingQuote(null);
                        setTermsAccepted(false);
                      }}
                    />
                    <small>Enter the two-letter ISO country code used for the tax and shipping quote.</small>
                  </label>
                    </>
                  )}
                  {checkoutMessage && <p className="checkout-message" role="alert">{checkoutMessage}</p>}
                  <div className="checkout-actions">
                    <button type="button" className="secondary" onClick={() => setCheckoutStep('cart')}>Back to bag</button>
                    <button type="submit" className="primary">Continue to review</button>
                  </div>
                </form>
              )}

              {checkoutStep === 'payment' && (
                <div className="checkout-review">
                  <div className="checkout-step-heading">
                    <h4>Payment and review</h4>
                    <p>Review the server-calculated discount, shipping, tax, and total before placing your order.</p>
                  </div>
                  <fieldset className="payment-method-picker">
                    <legend>Delivery method</legend>
                    {shippingOptions.map((option) => (
                      <label
                        className={`payment-method-option ${selectedShippingOptionId === option.id ? 'selected' : ''}`}
                        key={option.id}
                      >
                        <input
                          type="radio"
                          name="shipping-option"
                          value={option.id}
                          checked={selectedShippingOptionId === option.id}
                          onChange={() => {
                            setSelectedShippingOptionId(option.id);
                            setPricingQuote(null);
                            setTermsAccepted(false);
                            void refreshPricingQuote(option.id);
                          }}
                        />
                        <span className="payment-method-radio" aria-hidden="true" />
                        <span className="payment-method-copy">
                          <strong>{option.name}</strong>
                          <small>Estimated delivery in {option.estimatedDeliveryDays} days</small>
                        </span>
                        <span className="payment-method-badge">
                          {cart?.currency ?? 'USD'} {option.fee.toFixed(2)}
                        </span>
                      </label>
                    ))}
                    {shippingOptions.length === 0 && (
                      <p className="checkout-message" role="alert">
                        No delivery methods are available for this destination.
                      </p>
                    )}
                  </fieldset>
                  <div className="coupon-entry">
                    <label>
                      Coupon code
                      <input
                        maxLength={40}
                        autoCapitalize="characters"
                        value={couponCode}
                        onChange={(event) => {
                          setCouponCode(event.target.value.toUpperCase());
                          setPricingQuote(null);
                          setCouponMessage(null);
                          setTermsAccepted(false);
                        }}
                      />
                    </label>
                    <button
                      type="button"
                      className="secondary"
                      onClick={() => void refreshPricingQuote()}
                      disabled={isQuotingPrice}
                    >
                      {isQuotingPrice ? 'Calculating…' : 'Apply / update quote'}
                    </button>
                  </div>
                  {couponMessage && <p className="coupon-message" role="status">{couponMessage}</p>}
                  <fieldset className="payment-method-picker">
                    <legend>Payment method</legend>
                    {availablePaymentOptions.map((option) => (
                      <label
                        className={`payment-method-option ${selectedPaymentMethod === option.value ? 'selected' : ''}`}
                        key={option.value}
                      >
                        <input
                          type="radio"
                          name="payment-method"
                          value={option.value}
                          checked={selectedPaymentMethod === option.value}
                          onChange={() => {
                            setSelectedPaymentMethod(option.value);
                            setCheckoutMessage(null);
                            setTermsAccepted(false);
                          }}
                        />
                        <span className="payment-method-radio" aria-hidden="true" />
                        <span className="payment-method-copy">
                          <strong>{option.title}</strong>
                          <small>{option.description}</small>
                        </span>
                        <span className="payment-method-badge">{option.value === 'online' ? 'SECURE' : 'PAY LATER'}</span>
                      </label>
                    ))}
                  </fieldset>
                  {selectedPaymentMethod === 'cashondelivery' ? (
                    <div className="payment-environment-note">
                      <strong>Pay on delivery</strong>
                      <span>Your order is confirmed; payment is due when it is delivered.</span>
                    </div>
                  ) : (
                    <div className="payment-environment-note">
                      <strong>Razorpay secure checkout</strong>
                      <span>You'll be redirected to Razorpay to choose an available payment method. Your order is confirmed only after payment verification.</span>
                    </div>
                  )}
                  <div className="review-address">
                    <div>
                      <strong>Deliver to</strong>
                      <button type="button" onClick={() => setCheckoutStep('delivery')}>Edit</button>
                    </div>
                    {loggedInUser?.role === 'Customer' ? (
                      <>
                        <p>{customerAddresses.find((address) => address.id === selectedAddressId)?.recipientName}</p>
                        <p>{[
                          customerAddresses.find((address) => address.id === selectedAddressId)?.line1,
                          customerAddresses.find((address) => address.id === selectedAddressId)?.city,
                          customerAddresses.find((address) => address.id === selectedAddressId)?.stateOrRegion,
                          customerAddresses.find((address) => address.id === selectedAddressId)?.postalCode,
                          customerAddresses.find((address) => address.id === selectedAddressId)?.countryCode,
                        ].filter(Boolean).join(', ')}</p>
                        <p>{customerAddresses.find((address) => address.id === selectedAddressId)?.phone} · {deliveryForm.email}</p>
                      </>
                    ) : (
                      <>
                        <p>{deliveryForm.fullName}</p>
                        <p>{deliveryForm.address}, {deliveryForm.city}, {deliveryForm.postalCode}</p>
                        <p>{deliveryForm.phone} · {deliveryForm.email}</p>
                      </>
                    )}
                  </div>
                  <div className="review-order-items">
                    <strong>Items ({itemCount})</strong>
                    {cart?.items.map((item) => (
                      <div key={item.id}>
                        <span>{item.productName}{item.variantName ? ` · ${item.variantName}` : ''} × {item.quantity}</span>
                        <strong>{item.currency} {(item.unitPrice * item.quantity).toFixed(2)}</strong>
                      </div>
                    ))}
                  </div>
                  <div className="demo-payment-choice">
                    <span className="payment-mark">{selectedPaymentMethod === 'online' ? 'RZP' : 'COD'}</span>
                    <div>
                      <strong>{getPaymentMethodLabel(selectedPaymentMethod)}</strong>
                      <small>{selectedPaymentMethod === 'cashondelivery'
                        ? 'Payment is due at delivery.'
                        : 'Razorpay hosted checkout; payment status is confirmed by a signed callback or webhook.'}</small>
                    </div>
                  </div>
                  <div className="review-total">
                    <span>Items subtotal</span>
                    <strong>{pricingQuote?.currency ?? cart?.currency ?? 'USD'} {(pricingQuote?.subtotalAmount ?? cart?.totalAmount ?? 0).toFixed(2)}</strong>
                  </div>
                  {pricingQuote && (
                    <div className="pricing-breakdown" aria-label="Calculated order totals">
                      {pricingQuote.promotionDiscountAmount > 0 && (
                        <div>
                          <span>Coupon {pricingQuote.couponCode}</span>
                          <strong>−{pricingQuote.currency} {pricingQuote.promotionDiscountAmount.toFixed(2)}</strong>
                        </div>
                      )}
                      <div>
                        <span>Shipping · {pricingQuote.shippingMethod}</span>
                        <strong>{pricingQuote.currency} {pricingQuote.shippingAmount.toFixed(2)}</strong>
                      </div>
                      <div>
                        <span>Tax ({pricingQuote.taxRatePercentage.toFixed(2)}%)</span>
                        <strong>{pricingQuote.currency} {pricingQuote.taxAmount.toFixed(2)}</strong>
                      </div>
                      <div className="review-total">
                        <span>Order total</span>
                        <strong>{pricingQuote.currency} {pricingQuote.totalAmount.toFixed(2)}</strong>
                      </div>
                    </div>
                  )}
                  <label className="checkout-terms">
                    <input
                      type="checkbox"
                      checked={termsAccepted}
                      onChange={(event) => setTermsAccepted(event.target.checked)}
                    />
                    I confirm the delivery details and agree to proceed with this purchase.
                  </label>
                  {checkoutMessage && <p className="checkout-message" role="alert">{checkoutMessage}</p>}
                  <div className="checkout-actions">
                    <button type="button" className="secondary" onClick={() => setCheckoutStep('delivery')}>Back</button>
                    <button
                      type="button"
                      className="primary"
                      onClick={() => void handleCheckout()}
                      disabled={isSubmittingOrder || isQuotingPrice || !pricingQuote || !selectedShippingOptionId || !termsAccepted}
                    >
                      {isSubmittingOrder ? 'Processing…' : selectedPaymentMethod === 'cashondelivery' ? 'Place order' : 'Continue to secure payment'}
                    </button>
                  </div>
                </div>
              )}
              {checkoutStep === 'cart' && cart?.items.length ? (
                <div className="bag-totals">
                  <div><span>Subtotal</span><strong>{cart.currency} {cart.totalAmount.toFixed(2)}</strong></div>
                  <div><span>Delivery</span><strong>Calculated at checkout</strong></div>
                  <div className="bag-grand-total"><span>Total</span><strong>{cart.currency} {cart.totalAmount.toFixed(2)}</strong></div>
                </div>
              ) : null}
            </>
          )}

          <div className="order-history" id="orders">
            <p className="eyebrow">Order history</p>
            {orderHistoryError && <p className="order-history-error" role="alert">{orderHistoryError}</p>}
            {loggedInUser?.role === 'Customer' && (
              <section className="customer-support" aria-label="Customer support">
                <div className="section-header">
                  <div><h3>Customer support</h3><p>Open a private ticket and follow replies from our support team.</p></div>
                  <button type="button" className="secondary small-button" onClick={() => void loadCustomerSupportTickets()}>Refresh tickets</button>
                </div>
                {customerSupportError && <p className="order-history-error" role="alert">{customerSupportError}</p>}
                {customerSupportMessage && <p className="auth-message" role="status">{customerSupportMessage}</p>}
                <form className="support-ticket-form" onSubmit={(event) => void createCustomerSupportTicket(event)}>
                  <label>Subject<input required maxLength={180} value={supportTicketForm.subject} onChange={(event) => setSupportTicketForm((current) => ({ ...current, subject: event.target.value }))} /></label>
                  <label>Related order (optional)
                    <select value={supportTicketForm.orderId} onChange={(event) => setSupportTicketForm((current) => ({ ...current, orderId: event.target.value }))}>
                      <option value="">No specific order</option>
                      {orders.map((order) => <option key={order.orderId} value={order.orderId}>{order.orderNumber}</option>)}
                    </select>
                  </label>
                  <label>How can we help?
                    <textarea required maxLength={5000} value={supportTicketForm.body} onChange={(event) => setSupportTicketForm((current) => ({ ...current, body: event.target.value }))} />
                  </label>
                  <button type="submit" className="primary small-button">Create support ticket</button>
                </form>
                <div className="support-ticket-list">
                  {customerSupportTickets.map((ticket) => (
                    <article key={ticket.id}>
                      <div className="module-record-heading">
                        <div><strong>{ticket.ticketNumber} · {ticket.subject}</strong><span>{ticket.status} · {ticket.priority}</span></div>
                        {ticket.order && <small>Order {ticket.order.orderNumber}</small>}
                      </div>
                      <ol className="support-message-list">
                        {ticket.messages.map((message) => (
                          <li key={message.id}>
                            <strong>{message.authorRole} · {formatOrderDate(message.createdAtUtc)}</strong>
                            <p>{message.body}</p>
                          </li>
                        ))}
                      </ol>
                      {ticket.status !== 'Closed' && (
                        <div className="support-reply">
                          <label htmlFor={`support-reply-${ticket.id}`}>Reply</label>
                          <textarea
                            id={`support-reply-${ticket.id}`}
                            value={supportReplyForms[ticket.id] ?? ''}
                            onChange={(event) => setSupportReplyForms((current) => ({ ...current, [ticket.id]: event.target.value }))}
                          />
                          <button type="button" className="secondary small-button" onClick={() => void replyToCustomerSupportTicket(ticket.id)}>Send reply</button>
                        </div>
                      )}
                      <details><summary>Ticket timeline</summary><ol>{ticket.statusHistory.map((event) => <li key={event.id}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                    </article>
                  ))}
                  {customerSupportTickets.length === 0 && <p className="empty-cart">You have no support tickets yet.</p>}
                </div>
              </section>
            )}
            {customerPage === 'support' && loggedInUser?.role !== 'Customer' && (
              <section className="customer-support support-sign-in" aria-label="Customer support">
                <h3>Sign in to contact support</h3>
                <p>Customer support tickets are available to signed-in customers.</p>
                <button type="button" className="primary small-button" onClick={() => setShowAuth(true)}>Sign in</button>
              </section>
            )}
            {orders.length > 0 ? (
              <div className="order-list">
                {orders.map((order) => {
                  const normalizedStatus = order.status.toLowerCase();
                  const progressIndex = ['paid', 'pendingpayment', 'confirmed', 'paymentfailed'].includes(normalizedStatus)
                    ? 0
                    : orderProgressSteps.findIndex((step) => step.status === normalizedStatus);
                  const isTerminalStatus = ['cancelled', 'refunded'].includes(normalizedStatus);
                  const itemCount = order.items.reduce((quantity, item) => quantity + item.quantity, 0);
                  const itemSubtotal = order.items.reduce(
                    (subtotal, item) => subtotal + item.unitPrice * item.quantity,
                    0,
                  );
                  const isExpanded = expandedOrderIds.includes(order.orderId);
                  const formattedDate = formatOrderDate(order.createdAtUtc, {
                    year: 'numeric',
                    month: 'short',
                    day: 'numeric',
                    hour: 'numeric',
                    minute: '2-digit',
                  });

                  return (
                    <div className="order-card" key={order.orderId}>
                      <div className="order-card-header">
                        <div>
                          <strong>{order.orderNumber}</strong>
                          <small>
                            {formattedDate === 'Date unavailable' ? 'Order date unavailable' : `Placed ${formattedDate}`}
                          </small>
                        </div>
                        <button
                          type="button"
                          className="copy-order-button"
                          aria-label={`Copy order number ${order.orderNumber}`}
                          onClick={async () => {
                            try {
                              await navigator.clipboard.writeText(order.orderNumber);
                              setAuthMessage(`Copied order reference ${order.orderNumber}.`);
                            } catch {
                              setAuthMessage('Unable to copy the order reference.');
                            }
                          }}
                        >
                          Copy
                        </button>
                        <span className={`order-status status-${normalizedStatus}`}>
                          {getOrderStatusLabel(order.status)}
                        </span>
                      </div>
                      <div className="order-card-summary">
                        <p>{itemCount} item(s)</p>
                        <strong>{order.currency} {order.totalAmount.toFixed(2)}</strong>
                      </div>
                      <p className="order-item-preview">
                        {order.items.slice(0, 2).map((item) =>
                          `${item.productName}${item.variantName ? ` · ${item.variantName}` : ''}`).join(' · ')}
                        {order.items.length > 2 ? ` · +${order.items.length - 2} more` : ''}
                      </p>
                      <div className="order-card-actions">
                        <button
                          type="button"
                          className="order-link"
                          aria-expanded={isExpanded}
                          aria-controls={`order-detail-${order.orderId}`}
                          onClick={() => toggleOrderDetails(order.orderId)}
                        >
                          {isExpanded ? 'Hide order details' : 'View order details'}
                        </button>
                        {loggedInUser && ['pendingpayment', 'paymentfailed', 'confirmed'].includes(normalizedStatus) && (
                          <button
                            type="button"
                            className="order-link order-cancel"
                            onClick={() => void cancelOrder(order.orderId)}
                            disabled={cancellingOrderId === order.orderId}
                          >
                            {cancellingOrderId === order.orderId ? 'Cancelling…' : 'Cancel order'}
                          </button>
                        )}
                      </div>
                      {isExpanded && (
                        <div className="order-detail" id={`order-detail-${order.orderId}`}>
                          <div className="order-detail-heading">
                            <div>
                              <h4>Order details</h4>
                              <p>Order reference <strong>{order.orderNumber}</strong></p>
                            </div>
                            <span className={`order-status status-${normalizedStatus}`}>
                              {getOrderStatusLabel(order.status)}
                            </span>
                          </div>

                          {isTerminalStatus && (
                            <div className="order-terminal-note">
                              This order is {normalizedStatus}. It is no longer moving through delivery.
                            </div>
                          )}
                          {!isTerminalStatus && (
                            <div className="order-tracking">
                              <div className="order-tracking-heading">
                                <strong>Order progress</strong>
                                <span>Current status: {getOrderStatusLabel(order.status)}</span>
                              </div>
                              <ol className="order-progress" aria-label="Order progress">
                                {orderProgressSteps.map((step, index) => (
                                  <li
                                    className={index <= progressIndex ? 'is-complete' : ''}
                                    key={step.status}
                                    aria-current={index === progressIndex ? 'step' : undefined}
                                  >
                                    <span className="order-progress-marker">{index < progressIndex ? '✓' : index + 1}</span>
                                    <span>{step.label}</span>
                                  </li>
                                ))}
                              </ol>
                            </div>
                          )}
                          {(order.shipments?.length ?? 0) > 0 ? (
                            <section className="order-shipment-list">
                              <h5>Shipments by seller</h5>
                              {(order.shipments ?? []).map((shipment) => (
                                <article className="order-shipment-card" key={shipment.shipmentId}>
                                  <div className="order-shipment-heading">
                                    <div>
                                      <strong>{shipment.sellerName}</strong>
                                      <span>{shipment.items.map((item) =>
                                        `${item.productName}${item.variantName ? ` · ${item.variantName}` : ''} × ${item.quantity}`).join(' · ')}</span>
                                    </div>
                                    <span className={`order-status status-${shipment.status.toLowerCase()}`}>
                                      {getOrderStatusLabel(shipment.status)}
                                    </span>
                                  </div>
                                  <div className="order-tracking-note">
                                    {shipment.estimatedDeliveryAtUtc && (
                                      <p><strong>Estimated delivery:</strong> {formatOrderDate(shipment.estimatedDeliveryAtUtc, { year: 'numeric', month: 'long', day: 'numeric' })}</p>
                                    )}
                                    {shipment.carrierName && <p><strong>Carrier:</strong> {shipment.carrierName}</p>}
                                    {shipment.trackingNumber && <p><strong>Tracking number:</strong> {shipment.trackingNumber}</p>}
                                    {shipment.sellerContactEmail && (
                                      <p><strong>Seller contact:</strong> <a href={`mailto:${shipment.sellerContactEmail}`}>{shipment.sellerContactEmail}</a></p>
                                    )}
                                    {getHttpsTrackingUrl(shipment.trackingUrl) && (
                                      <a href={getHttpsTrackingUrl(shipment.trackingUrl)!} target="_blank" rel="noopener noreferrer">
                                        Track this seller shipment securely
                                      </a>
                                    )}
                                    {getHttpsTrackingUrl(shipment.labelUrl) && (
                                      <a href={getHttpsTrackingUrl(shipment.labelUrl)!} target="_blank" rel="noopener noreferrer">
                                        View shipment label
                                      </a>
                                    )}
                                  </div>
                                  {shipment.statusHistory.length > 0 && (
                                    <ol className="shipment-event-list">
                                      {[...shipment.statusHistory]
                                        .sort((first, second) => new Date(second.occurredAtUtc).getTime() - new Date(first.occurredAtUtc).getTime())
                                        .map((event) => (
                                          <li key={event.id}>
                                            <time dateTime={event.occurredAtUtc}>{formatOrderDate(event.occurredAtUtc, { year: 'numeric', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' })}</time>
                                            <strong>{getOrderStatusLabel(event.status)}</strong>
                                            <span>{event.description}{event.location ? ` · ${event.location}` : ''}</span>
                                          </li>
                                        ))}
                                    </ol>
                                  )}
                                </article>
                              ))}
                            </section>
                          ) : (
                            <section className="order-shipment-list">
                              <h5>Delivery estimate</h5>
                              <p className="order-tracking-note">
                                {order.estimatedDeliveryAtUtc
                                  ? `Estimated delivery: ${formatOrderDate(order.estimatedDeliveryAtUtc, { year: 'numeric', month: 'long', day: 'numeric' })}`
                                  : 'Shipment details will appear after fulfillment is arranged.'}
                              </p>
                              {getHttpsTrackingUrl(order.trackingUrl) && (
                                <a href={getHttpsTrackingUrl(order.trackingUrl)!} target="_blank" rel="noopener noreferrer">
                                  Track shipment securely
                                </a>
                              )}
                            </section>
                          )}

                          <div className="order-detail-columns">
                            <section className="order-detail-section">
                              <h5>Items in this order</h5>
                              {order.items.map((item) => (
                                <div className="order-detail-item" key={item.id}>
                                  <div>
                                    <strong>{item.productName}{item.variantName ? ` · ${item.variantName}` : ''}</strong>
                                    {(item.sku || item.variantSku) && <small>SKU: {item.sku ?? item.variantSku}</small>}
                                    <span>{item.currency} {item.unitPrice.toFixed(2)} each × {item.quantity}</span>
                                    {(item.productDiscountAmount ?? 0) > 0 && (
                                      <small>Product discount: {item.currency} {item.productDiscountAmount?.toFixed(2)}</small>
                                    )}
                                    {(item.promotionDiscountAmount ?? 0) > 0 && (
                                      <small>Coupon discount: {item.currency} {item.promotionDiscountAmount?.toFixed(2)}</small>
                                    )}
                                    {(item.taxAmount ?? 0) > 0 && (
                                      <small>Allocated tax: {item.currency} {item.taxAmount?.toFixed(2)}</small>
                                    )}
                                    {(item.sellerName || item.sellerContactEmail) && (
                                      <span>
                                        Sold by {item.sellerName ?? 'Marketplace seller'}
                                        {item.sellerContactEmail ? <> · <a href={`mailto:${item.sellerContactEmail}`}>{item.sellerContactEmail}</a></> : null}
                                      </span>
                                    )}
                                      {loggedInUser?.role === 'Customer' && normalizedStatus === 'delivered' && (
                                        <button
                                          type="button"
                                          className="secondary small-button"
                                          onClick={() => {
                                            setReturnItemForm({
                                              orderId: order.orderId,
                                              orderItemId: item.id,
                                              productName: item.productName,
                                              maxQuantity: item.quantity,
                                            });
                                            setReturnQuantity('1');
                                            setReturnError(null);
                                            setReturnMessage(null);
                                          }}
                                        >
                                          Request return
                                        </button>
                                      )}
                                  </div>
                                  <strong>{item.currency} {(item.unitPrice * item.quantity).toFixed(2)}</strong>
                                </div>
                              ))}
                              {returnItemForm?.orderId === order.orderId && (
                                <form className="return-request-form" onSubmit={(event) => void submitReturnRequest(event)}>
                                  <strong>Return {returnItemForm.productName}</strong>
                                  <label>
                                      Quantity (maximum {returnItemForm.maxQuantity})
                                      <input
                                        type="number"
                                        min={1}
                                        max={returnItemForm.maxQuantity}
                                        value={returnQuantity}
                                        onChange={(event) => setReturnQuantity(event.target.value)}
                                        required
                                      />
                                  </label>
                                  <label>
                                      Reason
                                      <textarea
                                        value={returnReason}
                                        onChange={(event) => setReturnReason(event.target.value)}
                                        maxLength={500}
                                        required
                                      />
                                  </label>
                                  {returnError && <p className="order-history-error" role="alert">{returnError}</p>}
                                  <div>
                                      <button type="submit" className="primary" disabled={isSubmittingReturn}>
                                        {isSubmittingReturn ? 'Submitting…' : 'Submit return'}
                                      </button>
                                      <button type="button" className="secondary" onClick={() => setReturnItemForm(null)}>
                                        Cancel
                                      </button>
                                  </div>
                                </form>
                              )}
                              <div className="order-total-row">
                                <span>Items subtotal</span>
                                <strong>{order.currency} {(order.subtotalAmount ?? itemSubtotal).toFixed(2)}</strong>
                              </div>
                              {(order.promotionDiscountAmount ?? 0) > 0 && (
                                <div className="order-total-row">
                                  <span>Coupon {order.couponCode}</span>
                                  <strong>−{order.currency} {order.promotionDiscountAmount?.toFixed(2)}</strong>
                                </div>
                              )}
                              {(order.shippingAmount ?? 0) > 0 && (
                                <div className="order-total-row">
                                  <span>Shipping · {order.shippingMethod ?? 'Standard'}</span>
                                  <strong>{order.currency} {order.shippingAmount?.toFixed(2)}</strong>
                                </div>
                              )}
                              {(order.taxAmount ?? 0) > 0 && (
                                <div className="order-total-row">
                                  <span>Tax ({(order.taxRatePercentage ?? 0).toFixed(2)}%)</span>
                                  <strong>{order.currency} {order.taxAmount?.toFixed(2)}</strong>
                                </div>
                              )}
                              {(order.adjustments ?? []).map((adjustment) => (
                                <div className="order-total-row" key={adjustment.id}>
                                  <span>{adjustment.type === 'Discount' ? 'Adjustment discount' : 'Adjustment charge'} · {adjustment.reason}</span>
                                  <strong>
                                    {adjustment.type === 'Discount' ? '−' : '+'}
                                    {adjustment.currency} {adjustment.amount.toFixed(2)}
                                  </strong>
                                </div>
                              ))}
                              <div className="order-total-row order-total-final">
                                <span>Order total</span>
                                <strong>{order.currency} {order.totalAmount.toFixed(2)}</strong>
                              </div>
                            </section>
                            <section className="order-detail-section">
                              <h5>Delivery details</h5>
                              <p><strong>Shipping address</strong><span>{order.shippingAddress}</span></p>
                              <p><strong>Delivery method</strong><span>{order.shippingMethod ?? 'Standard'}</span></p>
                              <p><strong>Order email</strong><span>{order.email}</span></p>
                              <p><strong>Payment method</strong><span>{getPaymentMethodLabel(order.paymentMethod)}</span></p>
                              <p>
                                <strong>Payment status</strong>
                                <span>
                                  {['pendingpayment', 'paymentfailed'].includes(normalizedStatus)
                                    ? order.paymentMethod?.toLowerCase() === 'cashondelivery'
                                      ? 'Payment due on delivery'
                                      : 'Online payment required'
                                    : normalizedStatus === 'confirmed'
                                      ? 'Payment due on delivery'
                                      : normalizedStatus === 'paid'
                                        ? 'Paid'
                                        : order.paymentProvider ?? 'Not paid'}
                                </span>
                              </p>
                              <p>
                                <strong>Order date</strong>
                                <span>{formatOrderDate(order.createdAtUtc)}</span>
                              </p>
                              {order.destinationCountryCode && (
                                <p>
                                  <strong>Destination / currency preference</strong>
                                  <span>{order.destinationCountryCode} · {order.destinationCurrencyPreference ?? order.currency} (no conversion applied)</span>
                                </p>
                              )}
                            </section>
                          </div>
                          {(order.statusHistory?.length ?? 0) > 0 && (
                            <section className="order-status-history">
                              <h5>Order updates</h5>
                              <ol>
                                {[...(order.statusHistory ?? [])]
                                  .sort((first, second) => new Date(second.occurredAtUtc).getTime() - new Date(first.occurredAtUtc).getTime())
                                  .map((event) => (
                                    <li key={event.id}>
                                      <time dateTime={event.occurredAtUtc}>{formatOrderDate(event.occurredAtUtc, { year: 'numeric', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' })}</time>
                                      <strong>{getOrderStatusLabel(event.status)}</strong>
                                      <span>{event.description}{event.location ? ` · ${event.location}` : ''}</span>
                                    </li>
                                  ))}
                              </ol>
                            </section>
                          )}
                        </div>
                      )}
                      {loggedInUser?.role === 'Customer' && (
                        <section className="customer-returns" aria-label="Return requests">
                          <div className="section-header">
                            <div>
                              <h3>Returns and refunds</h3>
                              <p>Returns for delivered orders are subject to the store return window, review, and inspection.</p>
                            </div>
                            <button type="button" className="secondary small-button" onClick={() => void loadReturnRequests()}>
                              Refresh
                            </button>
                          </div>
                          {returnError && <p className="order-history-error" role="alert">{returnError}</p>}
                          {returnMessage && <p className="auth-message" role="status">{returnMessage}</p>}
                          {returnRequests.length > 0 ? (
                            <div className="customer-return-list">
                              {returnRequests.map((request) => (
                                <article key={request.id}>
                                  <div>
                                    <strong>{request.orderNumber}</strong>
                                    <span>{request.items.map((item) =>
                                      `${item.productName}${item.variantName ? ` · ${item.variantName}` : ''} × ${item.quantity}`).join(' · ')}</span>
                                    <small>{request.reason}</small>
                                  </div>
                                  <span className={`order-status status-${request.status.toLowerCase()}`}>{request.status}</span>
                                  <ol>
                                    {request.statusHistory.map((event) => (
                                      <li key={event.id}>
                                        <time dateTime={event.occurredAtUtc}>
                                          {formatOrderDate(event.occurredAtUtc, { year: 'numeric', month: 'short', day: 'numeric' })}
                                        </time>
                                        <span>{event.status}: {event.description}</span>
                                      </li>
                                    ))}
                                  </ol>
                                </article>
                              ))}
                            </div>
                          ) : (
                            <p className="empty-cart">No return requests yet.</p>
                          )}
                        </section>
                      )}
                    </div>
                  );
                })}
              </div>
            ) : (
              <div className="order-history-empty">
                <strong>
                  {orderHistoryError
                    ? 'Order history is unavailable'
                    : loggedInUser
                      ? 'No orders yet'
                      : 'Guest order history'}
                </strong>
                <p>
                  {orderHistoryError
                    ? 'Check your connection and try again.'
                    : loggedInUser
                      ? 'Your order receipts and delivery progress will appear here after checkout.'
                      : 'Orders placed in this browser appear here. You can shop and check out without creating an account.'}
                </p>
                <button type="button" className="order-link" onClick={() => scrollToSection('catalog')}>
                  Explore products
                </button>
              </div>
            )}
          </div>
        </aside>
        <footer className="storefront-content-links" id="help">
          <div>
            <strong>Help and information</strong>
            {publicContentError && <span role="status">{publicContentError}</span>}
          </div>
          <nav aria-label="Store information pages">
            {publicContentPages.map((contentPage) => (
              <button key={contentPage.id} type="button" className="text-button" onClick={() => setSelectedContentPage(contentPage)}>
                {contentPage.title}
              </button>
            ))}
            {publicContentPages.length === 0 && <span>Store policies and help pages will appear here.</span>}
          </nav>
          <span className={`api-status api-status-${apiStatus}`} role="status">
            {apiStatus === 'ready' ? 'Store services available' : apiStatus === 'checking' ? 'Checking store services' : 'Store services unavailable'}
          </span>
        </footer>
      </main>

      {showSupport && loggedInUser?.role === 'Support' && (
        <section className="admin-panel support-desk-panel" id="support-desk">
          <div className="section-header">
            <div><p className="eyebrow">Support</p><h3>Customer support desk</h3></div>
            <button type="button" className="secondary" onClick={() => setShowSupport(false)}>Close support desk</button>
          </div>
          {adminSupportError && <p className="order-history-error" role="alert">{adminSupportError}</p>}
          {adminSupportMessage && <p className="auth-message" role="status">{adminSupportMessage}</p>}
          <div className="report-filter-row">
            <label>Search tickets<input value={adminSupportQuery} onChange={(event) => setAdminSupportQuery(event.target.value)} placeholder="Ticket, email, order number, or name" /></label>
            <label>Status
              <select value={adminSupportStatus} onChange={(event) => setAdminSupportStatus(event.target.value)}>
                <option value="">All statuses</option>{['Open', 'InProgress', 'WaitingForCustomer', 'Resolved', 'Closed'].map((status) => <option key={status}>{status}</option>)}
              </select>
            </label>
            <button type="button" className="secondary small-button" onClick={() => void loadAdminSupportTickets()}>Search tickets</button>
          </div>
          <form className="report-filter-row" onSubmit={(event) => void searchAdminSupportOrders(event)}>
            <label>Search orders<input required value={adminSupportOrderQuery} onChange={(event) => setAdminSupportOrderQuery(event.target.value)} placeholder="Order number or customer email" /></label>
            <button type="submit" className="secondary small-button">Find orders</button>
          </form>
          {adminSupportOrderResults.map((order) => (
            <article className="support-order-result" key={order.id}>
              <strong>{order.orderNumber} · {order.status}</strong>
              <span>{order.customerName} · {order.customerEmail} · {order.currency} {order.totalAmount.toFixed(2)}</span>
              <small>Payments: {order.paymentStatuses.join(', ') || 'none'} · Shipments: {order.shipmentStatuses.join(', ') || 'none'}</small>
            </article>
          ))}
          <div className="support-ticket-list">
            {adminSupportTickets.map((ticket) => (
              <article key={ticket.id}>
                <div className="module-record-heading">
                  <div><strong>{ticket.ticketNumber} · {ticket.subject}</strong><span>{ticket.customerName} · {ticket.customerEmail} · {ticket.status} · {ticket.priority}</span></div>
                  <button type="button" className="secondary small-button" onClick={() => setSelectedAdminSupportTicketId(ticket.id)}>Open</button>
                </div>
                {selectedAdminSupportTicketId === ticket.id && (
                  <>
                    {ticket.order && (
                      <>
                        <p>Order {ticket.order.orderNumber}: {ticket.order.status} · payments {ticket.order.paymentStatuses.join(', ') || 'none'} · shipments {ticket.order.shipmentStatuses.join(', ') || 'none'}</p>
                        <details><summary>Order timeline</summary><ol>{ticket.order.orderTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                        <details><summary>Payment timeline</summary><ol>{ticket.order.paymentTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                        <details><summary>Shipment timeline</summary><ol>{ticket.order.shipmentTimeline.map((event, index) => <li key={`${event.source}-${event.occurredAtUtc}-${index}`}>{event.status} · {event.description} · {formatOrderDate(event.occurredAtUtc)}</li>)}</ol></details>
                      </>
                    )}
                    <div className="report-filter-row">
                      <label>Status<select value={ticket.status} onChange={(event) => void updateAdminSupportTicket(ticket, { status: event.target.value })}>{['Open', 'InProgress', 'WaitingForCustomer', 'Resolved', 'Closed'].map((status) => <option key={status}>{status}</option>)}</select></label>
                      <label>Priority<select value={ticket.priority} onChange={(event) => void updateAdminSupportTicket(ticket, { priority: event.target.value })}>{['Low', 'Normal', 'High', 'Urgent'].map((priority) => <option key={priority}>{priority}</option>)}</select></label>
                      <button type="button" className="secondary small-button" onClick={() => void updateAdminSupportTicket(ticket, { assignedToId: loggedInUser.id })}>Assign to me</button>
                      <label>Assign staff user ID<input value={supportAssigneeId} onChange={(event) => setSupportAssigneeId(event.target.value)} placeholder="Admin or Support user GUID" /></label>
                      <button type="button" className="secondary small-button" disabled={!supportAssigneeId.trim()} onClick={() => void updateAdminSupportTicket(ticket, { assignedToId: supportAssigneeId.trim() })}>Assign</button>
                      <button type="button" className="secondary small-button" onClick={() => void updateAdminSupportTicket(ticket, { escalate: true })}>Escalate</button>
                    </div>
                    <ol className="support-message-list">
                      {ticket.messages.map((message) => <li key={message.id} className={message.isInternal ? 'internal-note' : ''}><strong>{message.isInternal ? 'Internal note' : message.authorRole} · {formatOrderDate(message.createdAtUtc)}</strong><p>{message.body}</p></li>)}
                    </ol>
                    <label>Reply or internal note<textarea value={adminSupportReply} onChange={(event) => setAdminSupportReply(event.target.value)} /></label>
                    <label className="checkbox-row"><input type="checkbox" checked={adminSupportInternalNote} onChange={(event) => setAdminSupportInternalNote(event.target.checked)} />Internal note only</label>
                    <button type="button" className="primary small-button" onClick={() => void replyAsSupportAgent()}>{adminSupportInternalNote ? 'Add internal note' : 'Send customer reply'}</button>
                    <details><summary>Ticket timeline</summary><ol>{ticket.statusHistory.map((history) => <li key={history.id}>{history.status} · {history.description} · {formatOrderDate(history.occurredAtUtc)}</li>)}</ol></details>
                  </>
                )}
              </article>
            ))}
            {adminSupportTickets.length === 0 && <p className="empty-cart">No matching support tickets.</p>}
          </div>
        </section>
      )}

      {selectedContentPage && (
        <div className="portal-overlay">
          <article className="portal-page content-page-view" role="dialog" aria-modal="true" aria-labelledby="content-page-title">
            <header className="portal-page-header">
              <div><p className="eyebrow">Store information</p><h2 id="content-page-title">{selectedContentPage.title}</h2></div>
              <button type="button" className="secondary small-button" onClick={() => setSelectedContentPage(null)}>Close</button>
            </header>
            <p>{selectedContentPage.summary}</p>
            {selectedContentPage.blocks.map((block, index) => (
              <div key={`${block.type}-${index}`} className="content-page-block">
                {block.type === 'Image' && block.imageUrl && <img src={block.imageUrl} alt={block.text || selectedContentPage.title} loading="lazy" referrerPolicy="no-referrer" />}
                {block.type === 'Link' && block.linkUrl && <a href={block.linkUrl} target="_blank" rel="noreferrer">{block.text}</a>}
                {block.type === 'Text' && <p className="content-plain-text">{block.text}</p>}
              </div>
            ))}
          </article>
        </div>
      )}

      {portalPage && (
        <div className="portal-overlay">
          <section
            className="portal-page"
            role="region"
            aria-labelledby="portal-page-title"
          >
            <header className="portal-page-header">
              <div>
                <p className="eyebrow">
                  {portalPage === 'account' ? (customerPage === 'addresses' ? 'Delivery details' : 'Customer centre') : 'MarketMate support'}
                </p>
                <h2 id="portal-page-title">
                  {portalPage === 'account'
                    ? customerPage === 'addresses' ? 'Saved addresses' : 'Your account'
                    : 'Help and support'}
                </h2>
              </div>
              <button
                type="button"
                className="secondary"
                onClick={() => navigateStorefront()}
              >
                Continue shopping
              </button>
            </header>

            <nav className="customer-portal-nav" aria-label="Customer account navigation">
              <button type="button" className={customerPage === 'account' ? 'active' : ''} onClick={() => navigateCustomerPage('account')}>Account</button>
              <button type="button" className={customerPage === 'addresses' ? 'active' : ''} onClick={() => navigateCustomerPage('addresses')}>Addresses</button>
              <button type="button" onClick={() => navigateCustomerPage('orders')}>Orders</button>
              <button type="button" onClick={() => navigateCustomerPage('support')}>Support</button>
              <button type="button" className={customerPage === 'help' ? 'active' : ''} onClick={() => navigateCustomerPage('help')}>Help</button>
            </nav>

            {portalPage === 'account' ? (
              <div className="account-page-content">
                {loggedInUser ? (
                  <>
                    <div className="account-welcome">
                      <span className="account-avatar" aria-hidden="true">
                        {loggedInUser.firstName.slice(0, 1).toUpperCase()}
                      </span>
                      <div>
                        <h3>Hello, {loggedInUser.firstName}</h3>
                        <p>{loggedInUser.email} · {loggedInUser.role}</p>
                      </div>
                    </div>

                    <div className="account-stat-grid">
                      <button type="button" onClick={() => navigateCustomerPage('orders')}>
                        <strong>{orders.length}</strong>
                        <span>Orders</span>
                      </button>
                      <button type="button" onClick={() => navigateCustomerPage('wishlist')}>
                        <strong>{wishlist.length}</strong>
                        <span>Saved items</span>
                      </button>
                      <button type="button" onClick={() => navigateCustomerPage('bag')}>
                        <strong>{itemCount}</strong>
                        <span>Bag items</span>
                      </button>
                    </div>

                    <form className="account-profile-form" onSubmit={(event) => void handleProfileSubmit(event)}>
                      <h3>Personal details</h3>
                      <label>
                        Email address
                        <input value={loggedInUser.email} readOnly />
                      </label>
                      <div className="checkout-form-row">
                        <label>
                          First name
                          <input
                            required
                            autoComplete="given-name"
                            value={profileForm.firstName}
                            onChange={(event) => setProfileForm((current) => ({ ...current, firstName: event.target.value }))}
                          />
                        </label>
                        <label>
                          Last name
                          <input
                            required
                            autoComplete="family-name"
                            value={profileForm.lastName}
                            onChange={(event) => setProfileForm((current) => ({ ...current, lastName: event.target.value }))}
                          />
                        </label>
                      </div>
                      {profileMessage && <p role="status" className="portal-message">{profileMessage}</p>}
                      <button type="submit" className="primary" disabled={isSavingProfile}>
                        {isSavingProfile ? 'Saving…' : 'Save account details'}
                      </button>
                    </form>

                    <form className="account-profile-form" onSubmit={(event) => void handleEmailChangeSubmit(event)}>
                      <h3>Change email address</h3>
                      <p>A verification link will be sent to the new address. Your current address stays active until you verify it.</p>
                      <label>
                        New email address
                        <input
                          type="email"
                          required
                          maxLength={320}
                          value={emailChange}
                          onChange={(event) => setEmailChange(event.target.value)}
                        />
                      </label>
                      {emailChangeMessage && <p role="status" className="portal-message">{emailChangeMessage}</p>}
                      <button type="submit" className="secondary" disabled={isRequestingEmailChange}>
                        {isRequestingEmailChange ? 'Sending…' : 'Send verification link'}
                      </button>
                    </form>

                    {loggedInUser.role === 'Customer' && (
                      <section className="account-profile-form address-book" aria-labelledby="address-book-title">
                        <div className="section-header">
                          <div>
                            <p className="eyebrow">Delivery</p>
                            <h3 id="address-book-title">Saved addresses</h3>
                          </div>
                          <span>{customerAddresses.length}/10</span>
                        </div>
                        {customerAddresses.map((address) => (
                          <article className="saved-address-card" key={address.id}>
                            <div>
                              <strong>{address.label}{address.isDefault ? ' · Default' : ''}</strong>
                              <span>{address.recipientName} · {address.phone}</span>
                              <span>{[address.line1, address.line2, address.city, address.stateOrRegion, address.postalCode, address.countryCode].filter(Boolean).join(', ')}</span>
                              <small>Currency preference: {address.currencyPreference}; product prices are not converted.</small>
                            </div>
                            <div className="saved-address-actions">
                              {!address.isDefault && (
                                <button type="button" className="order-link" onClick={() => void makeDefaultAddress(address)}>
                                  Make default
                                </button>
                              )}
                              <button type="button" className="order-link" onClick={() => editAddress(address)}>Edit</button>
                              <button type="button" className="order-link order-cancel" onClick={() => void deleteAddress(address)}>Delete</button>
                            </div>
                          </article>
                        ))}
                        {addressError && <p className="order-history-error" role="alert">{addressError}</p>}
                        {addressMessage && <p className="portal-message" role="status">{addressMessage}</p>}
                        {(customerAddresses.length < 10 || editingAddressId) ? (
                          <form className="address-editor" onSubmit={(event) => void handleAddressSubmit(event)}>
                            <h4>{editingAddressId ? 'Edit delivery address' : 'Add delivery address'}</h4>
                            <div className="checkout-form-row">
                              <label>
                                Address label
                                <input maxLength={40} required value={addressForm.label} onChange={(event) => setAddressForm({ ...addressForm, label: event.target.value })} />
                              </label>
                              <label>
                                Recipient name
                                <input maxLength={120} required autoComplete="name" value={addressForm.recipientName} onChange={(event) => setAddressForm({ ...addressForm, recipientName: event.target.value })} />
                              </label>
                            </div>
                            <div className="checkout-form-row">
                              <label>
                                Phone
                                <input maxLength={40} required autoComplete="tel" value={addressForm.phone} onChange={(event) => setAddressForm({ ...addressForm, phone: event.target.value })} />
                              </label>
                              <label>
                                Address line 1
                                <input maxLength={200} required autoComplete="address-line1" value={addressForm.line1} onChange={(event) => setAddressForm({ ...addressForm, line1: event.target.value })} />
                              </label>
                            </div>
                            <label>
                              Address line 2 (optional)
                              <input maxLength={200} autoComplete="address-line2" value={addressForm.line2 ?? ''} onChange={(event) => setAddressForm({ ...addressForm, line2: event.target.value })} />
                            </label>
                            <div className="checkout-form-row">
                              <label>
                                City
                                <input maxLength={100} required autoComplete="address-level2" value={addressForm.city} onChange={(event) => setAddressForm({ ...addressForm, city: event.target.value })} />
                              </label>
                              <label>
                                State / region
                                <input maxLength={100} required autoComplete="address-level1" value={addressForm.stateOrRegion} onChange={(event) => setAddressForm({ ...addressForm, stateOrRegion: event.target.value })} />
                              </label>
                            </div>
                            <div className="checkout-form-row">
                              <label>
                                Postal code
                                <input maxLength={20} required autoComplete="postal-code" value={addressForm.postalCode} onChange={(event) => setAddressForm({ ...addressForm, postalCode: event.target.value })} />
                              </label>
                              <label>
                                Country code (ISO 3166-1 alpha-2)
                                <input maxLength={2} minLength={2} pattern="[A-Za-z]{2}" required autoComplete="country" value={addressForm.countryCode} onChange={(event) => setAddressForm({ ...addressForm, countryCode: event.target.value.toUpperCase() })} />
                              </label>
                            </div>
                            <label>
                              Currency preference (ISO 4217)
                              <input maxLength={3} minLength={3} pattern="[A-Za-z]{3}" required value={addressForm.currencyPreference} onChange={(event) => setAddressForm({ ...addressForm, currencyPreference: event.target.value.toUpperCase() })} />
                            </label>
                            <label className="checkbox-row">
                              <input type="checkbox" checked={addressForm.isDefault} onChange={(event) => setAddressForm({ ...addressForm, isDefault: event.target.checked })} />
                              Set as default delivery address
                            </label>
                            <div className="checkout-actions">
                              {editingAddressId && (
                                <button type="button" className="secondary" onClick={() => { setEditingAddressId(null); setAddressForm(emptyAddressForm); }}>
                                  Cancel edit
                                </button>
                              )}
                              <button type="submit" className="primary" disabled={isSavingAddress}>
                                {isSavingAddress ? 'Saving…' : editingAddressId ? 'Update address' : 'Save address'}
                              </button>
                            </div>
                            <p className="admin-form-hint">Currency is a saved preference only. Prices and payment totals remain in the product/order currency until pricing is explicitly changed.</p>
                          </form>
                        ) : (
                          <p className="admin-form-hint">You can save up to 10 delivery addresses.</p>
                        )}
                      </section>
                    )}
                  </>
                ) : (
                  <div className="portal-empty-state">
                    <h3>Shop your way</h3>
                    <p>You can check out as a guest. Sign in or create an account to keep your orders together and edit your profile.</p>
                    <button
                      type="button"
                      className="primary"
                      onClick={() => {
                        setShowAuth(true);
                      }}
                    >
                      Sign in or create account
                    </button>
                  </div>
                )}
              </div>
            ) : (
              <div className="help-page-content">
                <div className="help-contact-card">
                  <span aria-hidden="true">✉</span>
                  <div>
                    <h3>We’re here to help</h3>
                    <p>For this demo, contact support is not connected to a live inbox. You can still manage orders and account details here.</p>
                  </div>
                </div>
                <div className="help-faq-list">
                  <details>
                    <summary>Can I place an order without signing in?</summary>
                    <p>Yes. Add items to your bag and continue as a guest. Guest order history is kept in this browser.</p>
                  </details>
                  <details>
                    <summary>Are UPI and card payments real?</summary>
                    <p>Online payments are handled by Razorpay's hosted checkout. The store marks an order paid only after validating Razorpay's signed callback or webhook. The store does not collect or store card credentials.</p>
                  </details>
                  <details>
                    <summary>How do I cancel an order?</summary>
                    <p>Sign in with the account used for the order, open Orders, and choose Cancel order while the order is eligible.</p>
                  </details>
                  <details>
                    <summary>Where can I see delivery tracking?</summary>
                    <p>Open your order details to see each seller shipment, its estimated delivery date, status history, and any carrier tracking link the Admin has recorded. Carrier updates can be entered manually or received through a configured signed carrier webhook; live carrier accounts and label generation are not integrated.</p>
                  </details>
                </div>
                <div className="portal-page-actions">
                  <button type="button" className="secondary" onClick={() => navigateStorefront()}>Continue shopping</button>
                  <button type="button" className="primary" onClick={() => navigateCustomerPage('orders')}>Go to orders</button>
                </div>
              </div>
            )}
          </section>
        </div>
      )}
      {showBackToTop && (
        <button
          type="button"
          className="back-to-top"
          aria-label="Back to top"
          onClick={() => window.scrollTo({ top: 0, behavior: 'smooth' })}
        >
          ↑
        </button>
      )}
    </div>
  );
}

export default App;
