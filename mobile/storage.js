function handleUpgradeEvent(event) {
    console.log('Creating DB');
    let newDB = event.target.result;

    newDB.onerror = function(event) {
        console.log('Something went wrong');
        console.log(event);
    };

    let newFavoritesStore = newDB.createObjectStore('favorites', {
        keyPath: 'uri'
    });

    newFavoritesStore.transaction.oncomplete = function(event) {
        console.log('Object stores created');
    };

    let newHistoryStore = newDB.createObjectStore('history', {
        autoIncrement: true
    });

    newHistoryStore.createIndex('timestamp', 'timestamp', {
        unique: false
    });

    newHistoryStore.createIndex('stampedURI', ['uri', 'timestamp'], {
        unique: false
    });
}

const database = new Promise((resolve,reject)=>{
    const request = window.indexedDB.open('WVBrowser');
    request.onerror = () => reject(request.error);
    request.onsuccess = () => resolve(request.result);
    request.onupgradeneeded = handleUpgradeEvent;
});
function queryDB(query) {
    database.then(query).catch(()=>toast('Не удалось открыть хранилище браузера'));
}
