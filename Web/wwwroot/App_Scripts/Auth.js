(function () {
    "use strict";

    document.addEventListener("DOMContentLoaded", function () {
        var form = document.getElementById("frmEmployeeVerify");
        var loader = document.getElementById("nhlsVerifyLoader");
        var submitBtn = document.getElementById("btnVerifyContinue");

        if (!form) {
            return;
        }

        form.addEventListener("submit", function (event) {
            if (!form.checkValidity()) {
                event.preventDefault();
                form.reportValidity();
                return;
            }

            if (loader) {
                loader.classList.add("is-active");
                loader.setAttribute("aria-hidden", "false");
            }

            if (submitBtn) {
                submitBtn.classList.add("is-loading");
                submitBtn.disabled = true;
            }
        });

        window.addEventListener("pageshow", function (event) {
            if (event.persisted) {
                if (loader) {
                    loader.classList.remove("is-active");
                    loader.setAttribute("aria-hidden", "true");
                }

                if (submitBtn) {
                    submitBtn.classList.remove("is-loading");
                    submitBtn.disabled = false;
                }
            }
        });
    });
})();