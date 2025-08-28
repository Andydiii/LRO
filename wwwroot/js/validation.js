async function validateForm(event) {
    event.preventDefault(); // Always prevent default now, since we'll submit via fetch

    let hasErrors = false;
    let emailInput = document.getElementById("SubmitterEmail");
    let errorContainer = document.getElementById("errorContainer");
    let form = document.getElementById("LRSForm");
    // submit form using fetch, ensuring that POST is called
    let formData = new FormData(form);

    errorContainer.innerHTML = "";
    let errors = new Set();

    let requiredFields = [
        "CompanyName", "SubmitterName", "LRO", "PlanNumber", "PINNumber", 
        "StructuralPartNumber", "StructuralPages", "ArchitecturalPartNumber", "ArchitecturalPages"
    ];

    let isAnyFieldEmpty = requiredFields.some(id => {
        let inputElement = document.getElementById(id);
        return inputElement && inputElement.value.trim() === "";
    });

    if (isAnyFieldEmpty) {
        errors.add(translations.fieldMissingErrorMessage);
        hasErrors = true;
    }

    let emailValue = emailInput.value.trim();
    let emailValid = /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(emailValue);
    if (!emailValid) {
        errors.add(translations.emailInvalidErrorMessage);
        hasErrors = true;
    }

    let fileInput = document.getElementById("fileInput");
    if (fileInput.files.length === 0) {
        errors.add(translations.missingFilesErrorMessage);
        hasErrors = true;
    } 
    // else {
    //     for (let i = 0; i < fileInput.files.length; i++) {
    //         formData.append("UploadedFiles", fileInput.files[i]);
    //     }
    // }

    if (hasErrors) {
        errorContainer.innerHTML = `
            <div class="ontario-alert ontario-alert--error">
                <div class="ontario-alert__header">
                    <div class="ontario-alert__header-icon">
                        <img src="/logos/ontario-icon-alert-error.svg" alt="Error icon" />
                    </div>
                    <h2 class="ontario-alert__header-title ontario-h4">${translations.thereIsAProblem}</h2>
                </div>
                <div class="ontario-alert__body">
                    <p>${translations.errorsWereFoundMessage}</p>
                    <ul>
                        ${[...errors].map(error => `<li>${error}</li>`).join("")}
                    </ul>
                </div>
            </div>
        `;
        errorContainer.scrollIntoView({ behavior: "smooth", block: "start" });
        return false;
    }

    

    const response = await fetch(form.action, {
        method: "POST",
        body: formData
    });

    // only do this stuff if POST is correctly executed
    if (response.ok) {
        document.querySelector(".container").classList.add('containerforsuccessmsg');
        document.querySelector(".form-container").classList.add('form-containerforSuccess');
        document.querySelector(".form-container").innerHTML =  `
            <div class="ontario-alert ontario-alert--success">
                <div class="ontario-alert__header">
                    <div class="ontario-alert__header-icon">
                        <svg class="ontario-icon" alt="" aria-hidden="true" focusable="false" sol:category="primary" viewBox="0 0 24 24" preserveAspectRatio="xMidYMid meet">
                            <use href="#ontario-icon-alert-success"></use>
                        </svg>
                    </div>
                    <h2 class="ontario-alert__header-title ontario-h4">${translations.submissionComplete}</h2>
                </div>
                <div class="ontario-alert__body">
                    <p>${translations.submissionConfirmationMessage}</p>
                </div>
            </div>
        `; 
    } 
    return false;
}
