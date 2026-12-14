(function (window) {
    "use strict";

    const errorCodes = {
        PLAN_WIDGET_LIMIT_REACHED: "widgets",
        PLAN_DOMAIN_LIMIT_REACHED: "domains",
        PLAN_SESSION_LIMIT_REACHED: "sessions_monthly",
        PLAN_DECISION_LIMIT_REACHED: "decisions_monthly"
    };

    function normalizeError (error) {
        return error?.responseJSON ||
            error?.body ||
            error?.data ||
            error ||
            {};
    }

    function isQuotaError (error) {
        const data = normalizeError(error);

        return Object.prototype.hasOwnProperty.call(
            errorCodes,
            data.code
        );
    }

    function getQuotaError (error) {
        const data = normalizeError(error);

        if (!isQuotaError(data)) {
            return null;
        }

        return {
            code: data.code,
            resource: data.resource || errorCodes[ data.code ],
            plan: data.plan || "",
            used: data.used ?? 0,
            limit: data.limit ?? null,
            remaining: data.remaining ?? 0,
            upgradeRequired: data.upgradeRequired === true,
            message: data.message ||
                "Your subscription limit has been reached."
        };
    }

    function formatLimit (value) {
        return value === null || value === undefined
            ? "Unlimited"
            : Number(value).toLocaleString();
    }

    function getUsageText (quota) {
        if (!quota) {
            return "";
        }

        return `${ formatLimit(quota.used) } / ${ formatLimit(quota.limit) }`;
    }

    function getUsagePercentage (quota) {
        if (!quota || quota.limit == null) {
            return 0;
        }

        if (Number(quota.limit) === 0) {
            return 100;
        }

        return Math.min(
            100,
            Math.max(
                0,
                Number(quota.used) /
                Number(quota.limit) * 100
            )
        );
    }

    function canCreate (quota) {
        if (!quota || quota.limit === undefined) {
            return false;
        }

        if (quota.limit === null) {
            return true;
        }

        return Number(quota.used) < Number(quota.limit);
    }

    function publishQuotaUpdate (quota) {
        if (!quota) {
            return;
        }

        document.dispatchEvent(
            new CustomEvent(
                "askpearls:subscription-quota-updated",
                {
                    detail: quota
                }
            )
        );
    }

    function publishQuotaError (error) {
        const quota = getQuotaError(error);

        if (!quota) {
            return false;
        }

        document.dispatchEvent(
            new CustomEvent(
                "askpearls:subscription-quota-exceeded",
                {
                    detail: quota
                }
            )
        );

        return true;
    }

    window.AskPearlsEntitlements = Object.freeze({
        isQuotaError,
        getQuotaError,
        formatLimit,
        getUsageText,
        getUsagePercentage,
        canCreate,
        publishQuotaUpdate,
        publishQuotaError
    });

})(window);