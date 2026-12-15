const editors = new Map();
let lastActiveEditor = null;

export function initializeEditor(element, placeholder = 'Enter your investigation and resolution details...') {
    if (!element || !element.isConnected) {
        return false;
    }

    let existingEditor = Quill.find(element);
    if (existingEditor) {
        editors.set(element, existingEditor);
        lastActiveEditor = existingEditor;
        return true;
    }

    const quillInstance = new Quill(element, {
        theme: 'snow',
        placeholder: placeholder,
        modules: {
            toolbar: [
                ['bold', 'italic', 'underline'],
                [{ list: 'ordered' }, { list: 'bullet' }],
                [{ align: [] }]
            ]
        }
    });

    editors.set(element, quillInstance);
    lastActiveEditor = quillInstance;
    return true;
}

export function getEditorContent(element) {
    const target = (element && editors.get(element)) || lastActiveEditor;
    if (!target) {
        return '';
    }

    return target.root.innerHTML;
}

export function clearEditor(element) {
    const target = (element && editors.get(element)) || lastActiveEditor;
    if (target) {
        target.setText('');
    }
}