const mvcBaseUrl = "/Aws/";
const csrfToken = document.querySelector('meta[name="csrf-token"]').getAttribute('content');
function showToast(message) {
    const toastEl = document.getElementById('errorToast');
    const toastBody = document.getElementById('toastMessage');
    toastBody.textContent = message;
    const toast = new bootstrap.Toast(toastEl, { delay: 4000 });
    toast.show();
}

function showSpinner() {
    $("#awsSpinnerOverlay").fadeIn(150).css("display", "flex");
}

function hideSpinner() {
    $("#awsSpinnerOverlay").fadeOut(150);
}

function resetAwsForm() {
    $("#accessKey").val("");
    $("#secretKey").val("");
    $("#regionDropdown").empty().append(`<option value="">-- Select Region --</option>`);
    $("#instanceTableBody").empty();
    $("#regionDropdownContainer").hide();
    $("#instanceTableContainer").hide();
    $("#clearBtn").hide();
}

$(document).ready(() => {
    $("#awsSection").show();
});

$(document).ready(function () {

    const path = window.location.pathname.toLowerCase();

    if (path.includes("/aws")) {
        $("#awsBtn").removeClass("btn-primary").addClass("btn-success");
        $("#azureBtn").removeClass("btn-success").addClass("btn-primary");
    }
    else if (path.includes("/azure")) {
        $("#azureBtn").removeClass("btn-primary").addClass("btn-success");
        $("#awsBtn").removeClass("btn-success").addClass("btn-primary");
    }
    
    $("#awsBtn").click(() => window.location.href = "/Aws/Index");
    $("#azureBtn").click(() => window.location.href = "/Azure/Index");
});



$("#getRegionsBtn").click(() => {
    const accessKey = $("#accessKey");
    const secretKey = $("#secretKey");
    let valid = true;

    accessKey.removeClass("is-invalid");
    secretKey.removeClass("is-invalid");

    if (!accessKey.val()) { accessKey.addClass("is-invalid"); valid = false; }
    if (!secretKey.val()) { secretKey.addClass("is-invalid"); valid = false; }

    if (!valid) return;

    showSpinner();

    $.ajax({
        url: mvcBaseUrl + "GetRegions",
        method: "POST",
        contentType: "application/json",
        headers: {
            "RequestVerificationToken": csrfToken 
        },
        data: JSON.stringify({ accessKey: accessKey.val(), secretKey: secretKey.val() }),
        success: function (result) {
            hideSpinner();

            if (!result.success) {
                showToast(result.error || "Failed to get regions");
                resetAwsForm();
                return;
            }

            const regions = result.regions || [];
            if (regions.length === 0) {
                showToast("No regions found with running VMs");
                resetAwsForm();
                return;
            }

            $("#regionDropdown").empty().append(`<option value="">-- Select Region --</option>`);
            regions.forEach(r => $("#regionDropdown").append(`<option value="${r}">${r}</option>`));
            $("#regionDropdownContainer").show();
        },
        error: function (xhr) {
            hideSpinner();
            showToast(`Failed to get regions: ${xhr.statusText}`);
            resetAwsForm();
        }
    });
});

$("#regionDropdown").change(() => {
    const region = $("#regionDropdown").val();
    const accessKey = $("#accessKey").val();
    const secretKey = $("#secretKey").val();

    if (!region) return;

    showSpinner();

    $.ajax({
        url: mvcBaseUrl + "GetInstances",
        method: "POST",
        contentType: "application/json",
        headers: {
            "RequestVerificationToken": csrfToken
        },
        data: JSON.stringify({ accessKey, secretKey, region }),
        success: function (result) {
            hideSpinner();

            if (!result.success) {
                showToast(result.error || "Failed to get instances");
                resetAwsForm();
                return;
            }

            const instances = result.data.instances || [];
            const tableBody = $("#instanceTableBody");
            tableBody.empty();

            instances.forEach(i => {
                tableBody.append(`
                    <tr>
                        <td>${i.instanceId}</td>
                        <td>${i.instanceType}</td>
                        <td>${i.state}</td>
                        <td>${i.privateIp}</td>
                        <td>${i.publicIp || "-"}</td>
                        <td>${i.availabilityZone}</td>
                        <td>${i.platform || "-"}</td>
                      <td>
                    <button class="btn btn-sm btn-outline-info getInfoBtn"
                        data-id="${i.instanceId}" 
                        data-ip="${i.publicIp}" 
                        data-os="${i.platform}">
                        Get Info
                    </button>
                </td>
                    </tr>
                `);
            });

            $("#instanceTableContainer").show();
            $("#clearBtn").show();
        },
        error: function (xhr) {
            hideSpinner();
            showToast(`Failed to load instances: ${xhr.statusText}`);
            resetAwsForm();
        }
    });
});


$(document).on("click", ".getInfoBtn", function () {
    const ip = $(this).data("ip") || "";
    $("#modalIp").val(ip);
    $("#instanceInfoModal").modal("show");
});


$("#fetchSystemInfoBtn").click(function () {
    const form = $("#instanceInfoForm")[0];
    if (!form.checkValidity()) {
        $(form).addClass("was-validated");
        return;
    }

    const ip = $("#modalIp").val().trim();
    const username = $("#modalUsername").val().trim();
    const password = $("#modalPassword").val().trim();

    showModalSpinner();

    $.ajax({
        url: mvcBaseUrl + "GetInstanceInfo",
        method: "POST",
        contentType: "application/json",
        headers: {
            "RequestVerificationToken": csrfToken
        },
        dataType: "json", 
        data: JSON.stringify({ ip, username, password }),
        success: function (result) {
            hideModalSpinner();
            if (!result.success) {
                $("#systemInfoResult").html(`<div class="text-danger">${result.error}</div>`);
                return;
            }

            const data = result.data;
            $("#systemInfoResult").html(`
            <pre class="bg-light p-2 border rounded"><code>${JSON.stringify(data, null, 2)}</code></pre>
        `);
        },
        error: function (xhr) {
            hideSpinner();
            $("#systemInfoResult").html(`<div class="text-danger">Error: ${xhr.statusText}</div>`);
        }
    });

});

$("#instanceInfoModal").on("hidden.bs.modal", function () {
    const form = $("#instanceInfoForm")[0];
    form.reset();
    $(form).removeClass("was-validated");
    $("#systemInfoResult").empty();
});



$("#clearBtn").click(() => {
    resetAwsForm();
});

$("#accessKey, #secretKey").on("input", function () {
    $(this).removeClass("is-invalid");
});

function showModalSpinner() {
    $("#modalSpinnerOverlay").fadeIn(150).css("display", "flex");
}

function hideModalSpinner() {
    $("#modalSpinnerOverlay").fadeOut(150);
}


//Azure
$(document).ready(function () {

    const path = window.location.pathname.toLowerCase();

    if (path.includes("/aws")) {
        $("#awsBtn").removeClass("btn-primary").addClass("btn-success");
        $("#azureBtn").removeClass("btn-success").addClass("btn-primary");
    }
    else if (path.includes("/azure")) {
        $("#azureBtn").removeClass("btn-primary").addClass("btn-success");
        $("#awsBtn").removeClass("btn-success").addClass("btn-primary");
    }

    $("#awsBtn").click(() => window.location.href = "/Aws/Index");
    $("#azureBtn").click(() => window.location.href = "/Azure/Index");
});


$(document).ready(() => {
    $("#azureSection").show();
});



