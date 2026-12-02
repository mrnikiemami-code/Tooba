export const CONTENT_MEDIA_ERROR_MESSAGES: Record<string, { fa: string; en: string }> = {
  "content.article.locale_locked": {
    fa: "زبان این مقاله به‌دلیل وجود محتوا یا وابستگی‌های ثبت‌شده قابل تغییر نیست.",
    en: "This article's language cannot be changed because content or dependencies are already set.",
  },
  "content.article.create_failed": {
    fa: "ایجاد پیش‌نویس مقاله ناموفق بود.",
    en: "Could not create the article draft.",
  },
  "content.author.not_found": {
    fa: "نویسنده یافت نشد.",
    en: "Author was not found.",
  },
  "content.author.inactive": {
    fa: "نویسندهٔ غیرفعال برای انتساب جدید مجاز نیست.",
    en: "An inactive author cannot be newly assigned.",
  },
  "content.author.required_for_publish": {
    fa: "برای انتشار مقاله باید یک نویسنده انتخاب شود.",
    en: "An author is required before publishing the article.",
  },
  "content.publish.not_ready": {
    fa: "مقاله هنوز برای انتشار آماده نیست. موارد الزامی را تکمیل کنید.",
    en: "The article is not ready to publish. Complete the required items.",
  },
  "content.publish.invalid_schedule": {
    fa: "زمان انتشار معتبر نیست.",
    en: "The publish schedule is invalid.",
  },
  "content.publish.forbidden": {
    fa: "انتشار برای این وضعیت مجاز نیست.",
    en: "Publishing is not allowed for this article state.",
  },
  "content.unpublish.invalid_state": {
    fa: "لغو انتشار فقط برای مقالهٔ منتشرشده مجاز است.",
    en: "Unpublish is only allowed for a published article.",
  },
  "content.preview.unavailable": {
    fa: "پیش‌نمایش در دسترس نیست.",
    en: "Preview is unavailable.",
  },
  "content.article.missing": {
    fa: "مقاله یافت نشد.",
    en: "Article was not found.",
  },
  "content.comment.not_found": {
    fa: "نظر یافت نشد.",
    en: "Comment was not found.",
  },
  "content.comment.article_not_found": {
    fa: "مقالهٔ این نظر در دسترس نیست.",
    en: "The article for this comment is unavailable.",
  },
  "content.comment.invalid_transition": {
    fa: "این تغییر وضعیت برای نظر مجاز نیست.",
    en: "That comment status change is not allowed.",
  },
  "content.comment.invalid_payload": {
    fa: "اطلاعات نظر معتبر نیست.",
    en: "The comment details are not valid.",
  },
  "content.comment.forbidden": {
    fa: "اجازهٔ تعدیل این نظر را ندارید.",
    en: "You are not allowed to moderate this comment.",
  },
  "content.comment.rejected": {
    fa: "درخواست تعدیل نظر انجام نشد.",
    en: "The comment moderation request could not be completed.",
  },
  "content.help.unavailable": {
    fa: "راهنما در دسترس نیست.",
    en: "Help content is temporarily unavailable.",
  },
  "content.article.already_archived": {
    fa: "مقاله قبلاً بایگانی شده است.",
    en: "The article is already archived.",
  },
  "content.article.archive_not_allowed": {
    fa: "بایگانی برای این مقاله مجاز نیست.",
    en: "Archive is not allowed for this article.",
  },
};

export const CONTENT_EDITOR_ERROR_MESSAGES: Record<string, { fa: string; en: string }> = {
  "content.update.rejected": {
    fa: "ذخیرهٔ مقاله انجام نشد. لطفاً ورودی‌ها را بررسی کنید.",
    en: "The article could not be saved. Please review the fields and try again.",
  },
  "content.category.language_mismatch": {
    fa: "زبان دسته‌بندی باید با زبان مقاله یکسان باشد.",
    en: "The category language must match the article language.",
  },
  "content.category.not_found": {
    fa: "دستهٔ مقاله یافت نشد.",
    en: "The article category was not found.",
  },
  "content.category.invalid_language": {
    fa: "زبان دسته نامعتبر است.",
    en: "The category language is not valid.",
  },
  "content.category.max_depth_exceeded": {
    fa: "دسته‌بندی مقاله حداکثر می‌تواند دو سطح داشته باشد.",
    en: "Article categories can have at most two levels.",
  },
  "content.category.invalid_parent": {
    fa: "والد انتخاب‌شده برای دسته معتبر نیست.",
    en: "The selected parent category is not valid.",
  },
  "content.category.inactive": {
    fa: "دستهٔ بایگانی‌شده برای انتساب جدید مجاز نیست.",
    en: "An archived category cannot be newly assigned.",
  },
  "content.category.cross_language_parent": {
    fa: "والد باید همان زبان دسته باشد.",
    en: "The parent category must use the same language.",
  },
  "content.category.slug_duplicate": {
    fa: "این نامک برای یک دستهٔ دیگر در همین زبان استفاده شده است.",
    en: "This slug is already used by another category in the same language.",
  },
  "content.tag.duplicate_name": {
    fa: "این برچسب قبلاً ثبت شده است.",
    en: "This tag already exists.",
  },
  "content.tag.language_mismatch": {
    fa: "زبان برچسب باید با زبان مقاله یکسان باشد.",
    en: "The tag language must match the article language.",
  },
  "content.tag.inactive": {
    fa: "برچسب غیرفعال برای انتساب جدید مجاز نیست.",
    en: "An inactive tag cannot be newly assigned.",
  },
  "content.tag.not_found": {
    fa: "برچسب یافت نشد.",
    en: "The tag was not found.",
  },
  "content.tag.invalid_name": {
    fa: "نام برچسب معتبر نیست.",
    en: "The tag name is not valid.",
  },
  "content.tag.invalid_language": {
    fa: "زبان برچسب نامعتبر است.",
    en: "The tag language is not valid.",
  },
  "content.tag.article_not_found": {
    fa: "مقاله برای انتساب برچسب یافت نشد.",
    en: "The article for tag assignment was not found.",
  },
  "content.article.media_not_found": {
    fa: "رسانهٔ انتخاب‌شده در دسترس نیست یا یافت نشد.",
    en: "The selected media asset is unavailable or was not found.",
  },
  "content.article.media.rejected": {
    fa: "اختصاص رسانه به مقاله ناموفق بود.",
    en: "Could not assign media to the article.",
  },
  "content.article.unsafe_body_media": {
    fa: "بدنه شامل رسانهٔ ناامن است. فقط تصاویر کتابخانه مجازند.",
    en: "The body contains unsafe media. Only library images are allowed.",
  },
};
