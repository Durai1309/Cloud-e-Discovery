const azureBaseUrl = "/Azure/";
const csrfToken = document.querySelector('meta[name="csrf-token"]').getAttribute('content');
console.log(csrfToken);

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
    $("#azureStorageTableBody").empty();
    $("#subscriptionDropdownContainer, #azureInstanceTableContainer, #storageButtonContainer, #azureStorageTableContainer, #clearAzureBtn").hide();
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
        headers: { "RequestVerificationToken": csrfToken },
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

            $("#resourceGroupDropdown")
                .empty()
                .append(`<option value="">-- Select Resource Group --</option>`);

            groups.forEach(g =>
                $("#resourceGroupDropdown").append(`<option value="${g}">${g}</option>`)
            );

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
        headers: { "RequestVerificationToken": csrfToken },
        data: JSON.stringify({
            resourceGroup: rg,
            tenantId: $("#tenantId").val(),
            subscriptionId: $("#subscriptionId").val(),
            clientId: $("#clientId").val(),
            clientSecret: $("#clientSecret").val()
        }),

        success: function (result) {
            const vms = result.getInstances || [];
            const tableBody = $("#azureInstanceTableBody");
            tableBody.empty();

            if (vms.length === 0) {
                tableBody.append(`
                    <tr><td colspan="8" class="text-center text-muted">
                        No virtual machines found in the selected resource group
                    </td></tr>
                `);
                $("#azureInstanceTableContainer").show();
            } else {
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
                        </tr>

                        <tr>
                            <td colspan="7">
                                <button class="btn btn-sm btn-outline-info getInfoBtn"
                                    data-vmname="${vm.vmName}"
                                    data-rg="${rg}">
                                    Get Info
                                </button>

                                <button class="btn btn-sm btn-outline-info ms-2 getRoleBtn"
                                    data-vmname="${vm.vmName}"
                                    data-rg="${rg}">
                                    Get Role
                                </button>

                                <button class="btn btn-sm btn-outline-info ms-2 getVmextensionsBtn"
                                    data-vmname="${vm.vmName}"
                                    data-rg="${rg}">
                                    Get Vm Extensions
                                </button>
                            </td>
                        </tr>
                    `);
                });
                $("#azureInstanceTableContainer").show();
                $("#storageButtonContainer").show();
            }

            
            $.ajax({
                url: azureBaseUrl + "GetStorageAccounts",
                method: "POST",
                contentType: "application/json",
                headers: { "RequestVerificationToken": csrfToken },
                data: JSON.stringify({
                    tenantId: $("#tenantId").val(),
                    clientId: $("#clientId").val(),
                    clientSecret: $("#clientSecret").val(),
                    subscriptionId: $("#subscriptionId").val(),
                    resourceGroup: rg
                }),

                success: function (storageResult) {
                    const body = $("#azureStorageTableBody");
                    body.empty();

                    if (!storageResult.success || !storageResult.storageAccounts.length) {
                        body.append(`
                            <tr>
                                <td colspan="5" class="text-center text-muted">
                                    No storage accounts found in this resource group
                                </td>
                            </tr>
                        `);
                    } else {
                        storageResult.storageAccounts.forEach(sa => {
                            body.append(`
                                <tr>
                                    <td>${sa.storageAccountName}</td>
                                    <td>${sa.storageAccountId}</td>
                                    <td>${sa.location}</td>
                                    <td>${sa.sku}</td>
                                    <td>${sa.kind}</td>
                                </tr>
                                <tr>
                                    <td colspan="7">
                                        <button class="btn btn-sm btn-outline-info getstorageAccountsBtn"
                                            data-storageAccountName="${sa.storageAccountName}"
                                            data-rg="${rg}">
                                            Get Storage Details
                                        </button>
                                    </td>
                                </tr>
                            `);
                        });

                    }
                    $("#azureStorageTableContainer").show();
                    hideAzureSpinner();
                },

                error: function () {
                    hideAzureSpinner();
                    showToast("Failed to load storage accounts");
                }
            });
          
            $.ajax({
                url: azureBaseUrl + "GetSqlServers",
                method: "GET",
                data: {
                    tenantId: $("#tenantId").val(),
                    clientId: $("#clientId").val(),
                    clientSecret: $("#clientSecret").val(),
                    subscriptionId: $("#subscriptionId").val(),
                    resourceGroupName: rg
                },

                success: function (result) {
                    const body = $("#azureSqlServersTableBody");
                    body.empty();

                    const sqlList = result.value || [];

                    if (sqlList.length === 0) {
                        body.append(`
                <tr>
                    <td colspan="5" class="text-center text-muted">
                        No SQL servers found in this resource group
                    </td>
                </tr>
            `);
                    } else {
                        sqlList.forEach(s => {
                            body.append(`
                    <tr>
                        <td>${s.serverName}</td>
                        <td>${s.serverId}</td>
                        <td>${s.location}</td>
                        <td>${s.fullyQualifiedDomainName}</td>
                        <td>${s.administratorLogin}</td>
                        <td>${s.publicNetworkAccess}</td>
                        <td>${s.identityType}</td>
                        <td>${s.tags}</td>
                        <td>${s.version}</td>
                        <td>${s.adminGroupLogin}</td>
                    </tr>

                    <tr>
                        <td colspan="4">
                            <button class="btn btn-sm btn-outline-info getSqlBlobBtn"
                                data-sqlserver="${s.serverName}"
                                data-rg="${rg}">
                                Get SQL Blob Storage
                            </button>

                            <button class="btn btn-sm btn-outline-info ms-2 getSqlDbBtn"
                                data-sqlserver="${s.serverName}"
                                data-rg="${rg}">
                                Get SQL Databases
                            </button>
                        </td>
                    </tr>
                `);
                        });
                    }

                    $("#azureSqlServersTableContainer").show();
                },

                error: function () {
                    showToast("Failed to load SQL Servers");
                }
            });

        },

        error: function () {
            hideAzureSpinner();
            showToast("Failed to load Azure VM instances");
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
        $("#vmInfoJson").text(JSON.stringify(result.data, null, 2));
        $("#vmInfoModal").modal("show");
    });
});

$(document).on("click", ".getRoleBtn", function () {
    const vmName = $(this).data("vmname");
    const rg = $(this).data("rg");
    showAzureSpinner();

    const apiUrl = "/Azure/GetVmRole" +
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
            return;
        }
        $("#vmRoleJson").text(JSON.stringify(result.data, null, 2));
        $("#vmRoleModal").modal("show");
    });
});

$(document).on("click", ".getVmextensionsBtn", function () {
    const vmName = $(this).data("vmname");
    const rg = $(this).data("rg");
    showAzureSpinner();

    const apiUrl = "/Azure/GetVmExtensions" +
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
            return;
        }
        $("#vmExtensionsJson").text(JSON.stringify(result.data, null, 2));
        $("#vmExtensionsModal").modal("show");
    });
});

//new
$(document).on("click", ".getstorageAccountsBtn", function () {
    const storageAccountName = $(this).attr("data-storageAccountName"); 
    const rg = $(this).attr("data-rg");

    if (!storageAccountName) {
        showToast("Storage account name is missing");
        return;
    }

    showAzureSpinner();

    const apiUrl = "/Azure/GetStorageDetails" +
        `?tenantId=${encodeURIComponent($("#tenantId").val())}` +
        `&clientId=${encodeURIComponent($("#clientId").val())}` +
        `&clientSecret=${encodeURIComponent($("#clientSecret").val())}` +
        `&subscriptionId=${encodeURIComponent($("#subscriptionId").val())}` +
        `&resourceGroupName=${encodeURIComponent(rg)}` +
        `&storageAccountName=${encodeURIComponent(storageAccountName)}`;

    $.get(apiUrl, function (result) {
        hideAzureSpinner();
        if (!result.success) {
            showToast(result.error);
            return;
        }
        $("#storageAccountsJson").text(JSON.stringify(result.data, null, 2));
        $("#storageAccountsModal").modal("show");
    });
});

$(document).on("click", ".getSqlBlobBtn", function () {
    const sqlServer = $(this).data("sqlserver");
    const rg = $(this).data("rg");

    showAzureSpinner();

    const apiUrl = "/Azure/GetSqlBlobStorage" +
        `?tenantId=${encodeURIComponent($("#tenantId").val())}` +
        `&clientId=${encodeURIComponent($("#clientId").val())}` +
        `&clientSecret=${encodeURIComponent($("#clientSecret").val())}` +
        `&subscriptionId=${encodeURIComponent($("#subscriptionId").val())}` +
        `&resourceGroupName=${encodeURIComponent(rg)}` +
        `&sqlServerName=${encodeURIComponent(sqlServer)}`;

    $.get(apiUrl, function (result) {
        hideAzureSpinner();

        $("#sqlBlobJson").text(JSON.stringify(result, null, 2));
        $("#sqlBlobModal").modal("show");
    });
});

$(document).on("click", ".getSqlDbBtn", function () {
    const sqlServer = $(this).data("sqlserver");
    const rg = $(this).data("rg");

    showAzureSpinner();
   
    const apiUrl = "/Azure/GetSqlDetails" +
        `?tenantId=${encodeURIComponent($("#tenantId").val())}` +
        `&clientId=${encodeURIComponent($("#clientId").val())}` +
        `&clientSecret=${encodeURIComponent($("#clientSecret").val())}` +
        `&subscriptionId=${encodeURIComponent($("#subscriptionId").val())}` +
        `&resourceGroupName=${encodeURIComponent(rg)}` +
        `&sqlServerName=${encodeURIComponent(sqlServer)}`;

    $.get(apiUrl, function (result) {
        hideAzureSpinner();

        if (!result.success) {
            showToast(result.error);
            return;
        }

       
        $("#sqlDbJson").text(JSON.stringify(result.data, null, 2));
        $("#sqlDbModal").modal("show");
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
    $("#azureSection").show();
});
