import type { components as Identity } from "./generated/identity";
import type { components as Profiles } from "./generated/profiles";
import type { components as Trips } from "./generated/trips";
import type { components as Requests } from "./generated/requests";
import type { components as Matching } from "./generated/matching";
import type { components as Orders } from "./generated/orders";
import type { components as Payments } from "./generated/payments";
import type { components as Notifications } from "./generated/notifications";
import type { components as Media } from "./generated/media";
import type { components as Reviews } from "./generated/reviews";
import type { components as Disputes } from "./generated/disputes";
import type { components as Chat } from "./generated/chat";
import type { components as Fraud } from "./generated/fraud";
import type { components as AdminBff } from "./generated/adminbff";

/**
 * ASP.NET's OpenAPI emits numeric fields as `number | string`. The API always returns real numbers,
 * so this narrows them back, recursively. Everything below is derived from the services' OpenAPI documents (`pnpm gen:api`).
 */
type Fix<T> = [T] extends [(infer U)[]]
  ? Fix<U>[]
  : [T] extends [object]
    ? { [K in keyof T]: Fix<T[K]> }
    : [number] extends [T]
      ? number | Extract<T, null | undefined>
      : T;

type Schema<C extends { schemas: unknown }, N extends keyof C["schemas"]> = Fix<C["schemas"][N]>;

export interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
  totalPages?: number;
}

// -------------------------------------------------------------------------------- identity
export type User = Schema<Identity, "UserDto">;
export type Session = Schema<Identity, "SessionDto">;
export type TwoFactorSetup = Schema<Identity, "TwoFactorSetupResponse">;
export type RecoveryCodes = Schema<Identity, "RecoveryCodesResponse">;
export type RegisterInput = Schema<Identity, "RegisterRequest">;
export type AdminUser = Schema<Identity, "AdminUserDto">;

// -------------------------------------------------------------------------------- profiles
export type MyProfile = Schema<Profiles, "MyProfileDto">;
export type Profile = Schema<Profiles, "ProfileDto">;
export type ProfileSummary = Schema<Profiles, "ProfileSummaryDto">;
export type UpdateProfileInput = Schema<Profiles, "UpdateProfileRequest">;
export type KycSubmission = Schema<Profiles, "KycSubmissionDto">;
export type SubmitKycInput = Schema<Profiles, "SubmitKycRequest">;

// -------------------------------------------------------------------------------- marketplace
export type Trip = Schema<Trips, "TripDto">;
export type TripInput = Schema<Trips, "TripRequest">;
export type Traveler = Schema<Trips, "TravelerSummary">;
export type DeliveryRequest = Schema<Requests, "RequestDto">;
export type DeliveryRequestInput = Schema<Requests, "RequestBody">;
export type Requester = Schema<Requests, "RequesterSummary">;
export type Offer = Schema<Matching, "OfferDto">;
export type OfferRevision = Schema<Matching, "RevisionDto">;
export type Match = Schema<Matching, "MatchDto">;
export type CreateOfferInput = Schema<Matching, "CreateOfferRequest">;

// -------------------------------------------------------------------------------- orders and money
export type Order = Schema<Orders, "OrderDto">;
export type OrderDetail = Schema<Orders, "OrderDetailDto">;
export type OrderTimelineEntry = Schema<Orders, "TimelineEntryDto">;
export type Payment = Schema<Payments, "PaymentDto">;
export type Quote = Schema<Payments, "QuoteDto">;
export type Checkout = Schema<Payments, "CheckoutDto">;
export type Wallet = Schema<Payments, "WalletDto">;
export type WalletBalance = Schema<Payments, "WalletBalanceDto">;
export type WalletTransaction = Schema<Payments, "WalletTransactionDto">;
export type Payout = Schema<Payments, "PayoutDto">;
export type RequestPayoutInput = Schema<Payments, "RequestPayoutRequest">;
export type FinanceSummary = Schema<Payments, "FinanceSummaryDto">;
export type LedgerEntry = Schema<Payments, "LedgerEntryDto">;

// -------------------------------------------------------------------------------- communication
export type NotificationItem = Schema<Notifications, "NotificationDto">;
export type NotificationPreferences = Schema<Notifications, "PreferencesDto">;
export type Conversation = Schema<Chat, "ConversationDto">;
export type ChatMessage = Schema<Chat, "MessageDto">;
export type FlaggedMessage = Schema<Chat, "FlaggedMessage">;

// -------------------------------------------------------------------------------- trust
export type Review = Schema<Reviews, "ReviewDto">;
export type OrderReviews = Schema<Reviews, "OrderReviewsDto">;
export type RatingSummary = Schema<Reviews, "RatingSummaryDto">;
export type Dispute = Schema<Disputes, "DisputeDto">;
export type DisputeDetail = Schema<Disputes, "DisputeDetailDto">;
export type DisputeMessage = Schema<Disputes, "DisputeMessageDto">;
export type FraudAlert = Schema<Fraud, "AlertDto">;
export type FraudStats = Schema<Fraud, "FraudStatsDto">;
export type UserRisk = Schema<Fraud, "UserRiskDto">;
export type BlockEntry = Schema<Fraud, "BlockEntryDto">;

// -------------------------------------------------------------------------------- media
export type UploadUrl = Schema<Media, "UploadUrlResponse">;
export type StoredFile = Schema<Media, "FileDto">;

// -------------------------------------------------------------------------------- admin console
export type AuditRecord = Schema<AdminBff, "AuditDto">;
export type Dashboard = Schema<AdminBff, "DashboardDto">;
export type MetricPoint = Schema<AdminBff, "MetricPoint">;
export type FeatureFlag = Schema<AdminBff, "FlagDto">;
export type DeadLetterQueue = Schema<AdminBff, "QueueDto">;
export type ServiceHealth = Schema<AdminBff, "ServiceHealthDto">;

// -------------------------------------------------------------------------------- status vocabularies (mirrors the services)
export const OrderStatus = {
  AwaitingPayment: "AwaitingPayment", Funded: "Funded", ItemPurchased: "ItemPurchased", InTransit: "InTransit",
  Delivered: "Delivered", Completed: "Completed", Cancelled: "Cancelled", Disputed: "Disputed", Refunded: "Refunded", OnHold: "OnHold",
} as const;
export type OrderStatusValue = (typeof OrderStatus)[keyof typeof OrderStatus];

/** The steps shown on the order tracker, in order. */
export const ORDER_STEPS: OrderStatusValue[] = ["AwaitingPayment", "Funded", "ItemPurchased", "InTransit", "Delivered", "Completed"];

export const ITEM_CATEGORIES = ["electronics", "clothing", "cosmetics", "books", "toys", "documents", "sports", "home", "baby", "other"] as const;

export const DISPUTE_REASONS = [
  "item_not_received", "item_not_as_described", "item_damaged", "wrong_item",
  "traveler_unresponsive", "requester_unresponsive", "handover_problem", "other",
] as const;

export const FilePurpose = {
  KycDocument: "kyc-document", KycSelfie: "kyc-selfie", Avatar: "avatar",
  ItemImage: "item-image", DisputeEvidence: "dispute-evidence", ChatAttachment: "chat-attachment",
} as const;

export const DOCUMENT_TYPES = ["Passport", "NationalId", "DrivingLicense"] as const;
export const PAYOUT_METHODS = ["bank_transfer", "paypal", "wise", "instapay", "vodafone_cash"] as const;
