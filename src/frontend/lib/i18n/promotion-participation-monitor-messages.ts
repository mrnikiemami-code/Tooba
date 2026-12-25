/** Central participation monitoring resources; composed by the existing preview resource maps. */

export const faParticipationMonitor = {
  participationTotalsExcluded: "{count} کنار گذاشته‌شده",
  participationTotalsSupersededHistory: "{count} درخواست مربوط به نسخه‌های قبلی",
  participationCurrentRevisionUnavailable: "درخواست‌های نسخهٔ تأییدشدهٔ جاری در دسترس نیست.",
  participationConfirmedRosterUnavailable: "فهرست پاسخ‌های مربوط به همین نسخه در دسترس نیست؛ فهرست کالاهای فعلی جایگزین آن نمی‌شود.",
  participationRefresh: "به‌روزرسانی",
  participationConfirmedRecipients: "فروشندگان دریافت‌کننده درخواست: {count}",
  participationMonitoringTitle: "پاسخ فروشندگان",
  participationTotalsAccepted: "{count} پذیرفته",
  participationTotalsPending: "{count} در انتظار",
  participationTotalsDeclined: "{count} ردشده",
  participationTotalsNoResponse: "{count} بدون پاسخ",
  participationTotalsChanged: "{count} نیازمند تأیید مجدد",
} as const;

type ParticipationMonitorMessages = { readonly [K in keyof typeof faParticipationMonitor]: string };

export const enParticipationMonitor: ParticipationMonitorMessages = {
  participationTotalsExcluded: "{count} excluded",
  participationTotalsSupersededHistory: "{count} requests from previous revisions",
  participationCurrentRevisionUnavailable: "The current confirmed revision's requests are unavailable.",
  participationConfirmedRosterUnavailable: "The response list for this revision is unavailable; the current item list cannot replace it.",
  participationRefresh: "Refresh",
  participationConfirmedRecipients: "Seller request recipients: {count}",
  participationMonitoringTitle: "Seller responses",
  participationTotalsAccepted: "{count} accepted",
  participationTotalsPending: "{count} pending",
  participationTotalsDeclined: "{count} declined",
  participationTotalsNoResponse: "{count} no response",
  participationTotalsChanged: "{count} need re-confirmation",
};

export const ruParticipationMonitor: ParticipationMonitorMessages = {
  participationTotalsExcluded: "Исключено: {count}",
  participationTotalsSupersededHistory: "Запросов предыдущих версий: {count}",
  participationCurrentRevisionUnavailable: "Запросы текущей утверждённой версии недоступны.",
  participationConfirmedRosterUnavailable: "Ответы этой версии недоступны; текущий список товаров не заменяет их.",
  participationRefresh: "Обновить",
  participationConfirmedRecipients: "Получателей запросов среди продавцов: {count}",
  participationMonitoringTitle: "Ответы продавцов",
  participationTotalsAccepted: "{count} принято",
  participationTotalsPending: "{count} в ожидании",
  participationTotalsDeclined: "{count} отклонено",
  participationTotalsNoResponse: "{count} без ответа",
  participationTotalsChanged: "{count} требуют повторного подтверждения",
};
