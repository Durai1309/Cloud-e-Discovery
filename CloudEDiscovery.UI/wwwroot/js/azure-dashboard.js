const azureBaseUrl = "/Azure/";

function showToast(message) {
    const toastEl = document.getElementById('errorToast');
    const toastBody = document.getElementById('toastMessage');
    toastBody.textContent = message;
    const toast = new bootstrap.Toast(toastEl, { delay: 4000 });
    toast.show();
}


function showAzureSpinner() {
    $("#azureSpinnerOverlay").fadeIn(150).css("display", "flex");
}
function hideAzureSpinner() {
    $("#azureSpinnerOverlay").fadeOut(150);
}

function resetAzureForm() {
    $("#tenantId, #subscriptionId, #clientId, #clientSecret").val("");
    $("#resourceGroupDropdown").empty().append(`<option value="">-- Select Resource Group --</option>`);
    $("#azureInstanceTableBody").empty();
    $("#subscriptionDropdownContainer, #azureInstanceTableContainer, #clearAzureBtn").hide();
}


$("#getResourcesBtn").click(() => {
    const tenantId = $("#tenantId");
    const subscriptionId = $("#subscriptionId");
    const clientId = $("#clientId");
    const clientSecret = $("#clientSecret");
    let valid = true;

    [tenantId, subscriptionId, clientId, clientSecret].forEach(i => i.removeClass("is-invalid"));

    if (!tenantId.val().trim()) { tenantId.addClass("is-invalid"); valid = false; }
    if (!subscriptionId.val().trim()) { subscriptionId.addClass("is-invalid"); valid = false; }
    if (!clientId.val().trim()) { clientId.addClass("is-invalid"); valid = false; }
    if (!clientSecret.val().trim()) { clientSecret.addClass("is-invalid"); valid = false; }

    if (!valid) return;

    showAzureSpinner();

    $.ajax({
        url: azureBaseUrl + "GetResources",
        method: "POST",
        contentType: "application/json",
        data: JSON.stringify({
            tenantId: tenantId.val(),
            subscriptionId: subscriptionId.val(),
            clientId: clientId.val(),
            clientSecret: clientSecret.val()
        }),
        success: function (result) {
            hideAzureSpinner();

            if (!result.success) {
                showToast(result.error || "Failed to fetch resources");
                resetAzureForm();
                return;
            }

            const groups = result.resourceGroups || [];
            if (groups.length === 0) {
                showToast("No Resource Groups found");
                resetAzureForm();
                return;
            }

            $("#resourceGroupDropdown").empty().append(`<option value="">-- Select Resource Group --</option>`);
            groups.forEach(g => $("#resourceGroupDropdown").append(`<option value="${g}">${g}</option>`));
            $("#subscriptionDropdownContainer").show();
            $("#clearAzureBtn").show();
        },
        error: function (xhr) {
            hideAzureSpinner();
            showToast(`Failed to get resources: ${xhr.statusText}`);
            resetAzureForm();
        }
    });
});


$("#resourceGroupDropdown").change(() => {
    const rg = $("#resourceGroupDropdown").val();
    if (!rg) return;

    showAzureSpinner();

    $.ajax({
        url: azureBaseUrl + "GetInstances",
        method: "POST",
        contentType: "application/json",
        data: JSON.stringify({
            resourceGroup: rg,
            tenantId: $("#tenantId").val(),
            subscriptionId: $("#subscriptionId").val(),
            clientId: $("#clientId").val(),
            clientSecret: $("#clientSecret").val()
        }),
        success: function (result) {
            hideAzureSpinner();

            if (!result.success) {
                showToast(result.error || "Failed to fetch Azure VMs");
                resetAzureForm();
                return;
            }
            const vms = result.getInstances || [];

            const tableBody = $("#azureInstanceTableBody");
            tableBody.empty();

            if (vms.length === 0) {
                tableBody.append(` <tr><td colspan = "8" class = "text-center text-muted">
            No virtual machines found in the selected resource group</ td></ tr>
                `);
                $("#azureInstanceTableContainer").show();
                return;
            }

            vms.forEach(vm => {
                tableBody.append(`
            <tr>
            <td>${vm.vmName || "-"}</td>
            <td>${vm.vmId || "-"}</td>
            <td>${vm.size || "-"}</td>
            <td>${vm.faultDomain || "-"}</td>
            <td>${vm.updateDomain || "-"}</td>
            <td>${vm.cpuCores || "-"}</td>
            <td>${vm.memoryMb || "-"}</td>
            <td>
                <button class="btn btn-sm btn-outline-info getInfoBtn"
                    data-vmname="${vm.vmName}"
                    data-rg="${$("#resourceGroupDropdown").val()}">
                    Get Info
                </button>

            </td>
        </tr>
    `);
            });


            $("#azureInstanceTableContainer").show();
        },

        error: function (xhr) {
            hideAzureSpinner();
            showToast(`Failed to load Azure instances : $ { xhr.statusText }`);

        }
    });
});


$(document).on("click", ".getInfoBtn", function () {

    const vmName = $(this).data("vmname");
    const rg = $(this).data("rg");

    showAzureSpinner();

    const apiUrl = "/Azure/GetVmInfo" +
        `?tenantId=${encodeURIComponent($("#tenantId").val())}` +
        `&clientId=${encodeURIComponent($("#clientId").val())}` +
        `&clientSecret=${encodeURIComponent($("#clientSecret").val())}` +
        `&subscriptionId=${encodeURIComponent($("#subscriptionId").val())}` +
        `&resourceGroupName=${encodeURIComponent(rg)}` +
        `&vmName=${encodeURIComponent(vmName)}`;

    $.get(apiUrl, function (result) {
        hideAzureSpinner();

        if (!result.success) {
            showToast(result.error);
            resetAzureForm();
            return;
        }
        const data = result.data;
        $("#vmInfoJson").text(JSON.stringify(data, null, 2));
        $("#vmInfoModal").modal("show");
    });
});


$("#clearAzureBtn").click(() => resetAzureForm());
$("#tenantId, #subscriptionId, #clientId, #clientSecret").on("input", function () {
    $(this).removeClass("is-invalid");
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


$(document).ready(() => {
    $("#azureSection").show();
});

