const INVALID_HISTORY_ID = -1;

function submittedSearch(text,uri){
    if(incognito||typeof text!=='string')return;
    text=text.trim();
    const engine=Object.keys(engines).find(v=>searchTerms(uri,v)===text);
    if(engine)addHistoryItem({uri:engines[engine]+encodeURIComponent(text),title:text,
        timestamp:new Date(),favicon:'',localSearch:true,engine});
}
function canonicalHistorySearch(uri){
    for(const engine of Object.keys(engines)){
        const text=searchTerms(uri,engine);
        if(text!==null)return engines[engine]+encodeURIComponent(text);
    }
    return '';
}
function ageSearchSuggestions(){if(typeof resetMatchHistory==='function')resetMatchHistory()}
function notifyHistorySync(){if(typeof glassCloud!=='undefined'&&glassCloud.historyOn())glassCloud.notifyLocalChange()}


function addHistoryItem(item, callback) {
    queryDB((db) => {
        let transaction = db.transaction(['history'], 'readwrite');
        let historyStore = transaction.objectStore('history');

        // Check if an item for this URI exists on this day
        let currentDate = new Date();
        let year = currentDate.getFullYear();
        let month = currentDate.getMonth();
        let date = currentDate.getDate();
        let todayDate = new Date(year, month, date);

        let existingItemsIndex = historyStore.index('stampedURI');
        let lowerBound = [item.uri, todayDate];
        let upperBound = [item.uri, currentDate];
        let range = IDBKeyRange.bound(lowerBound, upperBound);
        const canonical=item.localSearch?'':canonicalHistorySearch(item.uri);
        const useExisting=id=>{if(callback)callback(id)};
        const saveURI=()=>{
            const request=existingItemsIndex.openCursor(range);
            request.onsuccess=()=>{
                const cursor=request.result;
                if(cursor?.value.localSearch&&!item.localSearch){useExisting(cursor.primaryKey);return}
                const write=cursor?cursor.update(item):historyStore.add(item);
                write.onsuccess=()=>useExisting(write.result);
            };
        };
        transaction.oncomplete=()=>{ageSearchSuggestions();if(!item.localSearch)notifyHistorySync()};
        if(!canonical||canonical===item.uri){saveURI();return}
        const related=existingItemsIndex.openCursor(IDBKeyRange.bound([canonical,todayDate],[canonical,currentDate]));
        related.onsuccess=()=>{
            if(!related.result){saveURI();return}
            if(related.result.value.localSearch){useExisting(related.result.primaryKey);return}
            related.result.continue();
        }
    });
}

function updateHistoryItem(id, item, callback) {
    if (!id) {
        return;
    }

    queryDB((db) => {
        let transaction = db.transaction(['history'], 'readwrite');
        let historyStore = transaction.objectStore('history');
        let storedItemRequest = historyStore.get(id);
        storedItemRequest.onsuccess = function(event) {
            let storedItem = event.target.result;
            if (!storedItem || storedItem.localSearch) return;
            item.timestamp = storedItem.timestamp;

            let updateRequest = historyStore.put(item, id);

            updateRequest.onsuccess = function(event) {
                if (callback) {
                    callback();
                }
            };
        };

    });
}

function getHistoryItems(from, n, callback) {
    if (n <= 0 || from < 0) {
        if (callback) {
            callback([]);
        }
    }

    queryDB((db) => {
        let transaction = db.transaction(['history']);
        let historyStore = transaction.objectStore('history');
        let timestampIndex = historyStore.index('timestamp');
        let cursorRequest = timestampIndex.openCursor(null, 'prev');

        let current = 0;
        let items = [];
        cursorRequest.onsuccess = function(event) {
            let cursor = event.target.result;

            if (!cursor || current >= from + n) {
                if (callback) {
                    callback(items);
                }

                return;
            }

            if (current >= from) {
                items.push({
                    id: cursor.primaryKey,
                    item: cursor.value
                });
            }

            ++current;
            cursor.continue();
        };
    });
}

function removeHistoryItem(id, callback) {
    queryDB((db) => {
        let transaction = db.transaction(['history'], 'readwrite');
        let historyStore = transaction.objectStore('history');
        transaction.oncomplete=()=>{ageSearchSuggestions();notifyHistorySync()};
        let removeItemRequest = historyStore.delete(id);

        removeItemRequest.onerror = function(event) {
            console.log(`Could not remove history item with ID: ${id}`);
            console.log(event.target.error.message);
        };

        removeItemRequest.onsuccess = function(event) {
            if (callback) {
                callback();
            }
        };
    });
}

function clearHistory(callback) {
    queryDB((db) => {
        let transaction = db.transaction(['history'], 'readwrite');
        let historyStore = transaction.objectStore('history');
        transaction.oncomplete=()=>{ageSearchSuggestions();notifyHistorySync()};
        let clearRequest = historyStore.clear();

        clearRequest.onsuccess = function(event) {
            if (callback) {
                callback();
            }
        };
    });
}
