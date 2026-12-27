import {DatabaseSync} from 'node:sqlite';
import pg from 'pg';
import {randomBytes} from 'node:crypto';
const newGoogleAccount=()=>({login:'g_'+randomBytes(14).toString('hex'),salt:randomBytes(32).toString('hex'),hash:randomBytes(64)});

const schema = [
    'CREATE TABLE IF NOT EXISTS users (login TEXT PRIMARY KEY, salt TEXT NOT NULL, hash HASH_TYPE NOT NULL, data TEXT)',
    'CREATE TABLE IF NOT EXISTS sessions (key TEXT PRIMARY KEY, login TEXT NOT NULL, expires BIGINT NOT NULL)',
    'CREATE TABLE IF NOT EXISTS vaults (login TEXT PRIMARY KEY, rev INTEGER NOT NULL, payload TEXT NOT NULL)',
    'CREATE INDEX IF NOT EXISTS sessions_expires ON sessions(expires)'
];

export async function makeDatabase({url, filename, postgresClient}){
    if(url || postgresClient){
        const client=postgresClient || new pg.Pool({connectionString:url,max:2,connectionTimeoutMillis:10000});
        // pg evicts disconnected idle connections. Keep the service alive so the
        // next request can acquire a new one. Never log connection details.
        if(!postgresClient)client.on('error',()=>console.warn('Idle PostgreSQL connection lost'));
        for(const statement of schema)await client.query(statement.replace('HASH_TYPE','BYTEA'));
        const query=(sql,args)=>{
            let count=0;
            return client.query(sql.replace(/\?/g,()=>'$'+(++count)),args);
        };
        return {
            async googleAccount(subject,sessionKey,expires){
                // PostgreSQL pool transactions must use a single acquired connection.
                // A concurrent first sign-in can only create one mapping; the loser
                // rolls back its provisional user, then fetches the committed winner.
                for(let attempt=0;attempt<3;attempt++){
                    const cx=await client.connect();
                    try{
                        await cx.query('BEGIN');
                        let row=(await cx.query('SELECT i.login FROM google_identities i JOIN users u ON u.login=i.login WHERE subject=$1',[subject])).rows[0];
                        if(!row){
                            row=newGoogleAccount();
                            await cx.query('INSERT INTO users (login,salt,hash,data) VALUES ($1,$2,$3,NULL)',[row.login,row.salt,row.hash]);
                            await cx.query('INSERT INTO google_identities (subject,login) VALUES ($1,$2)',[subject,row.login]);
                        }
                        await cx.query('INSERT INTO sessions (key,login,expires) VALUES ($1,$2,$3)',[sessionKey,row.login,expires]);
                        await cx.query('COMMIT');
                        return row.login;
                    }catch(error){
                        await cx.query('ROLLBACK');
                        if(error.code!=='23505'||attempt===2)throw error;
                    }finally{cx.release()}
                }
                throw new Error('Google account allocation failed');
            },
            async get(sql,...args){
                const row=(await query(sql,args)).rows[0];
                if(row?.hash)row.hash=Buffer.from(row.hash);
                return row;
            },
            async all(sql,...args){return (await query(sql,args)).rows},
            async run(sql,...args){return {changes:(await query(sql,args)).rowCount}},
            async close(){if(client.end)await client.end()}
        };
    }
    const client=new DatabaseSync(filename);
    for(const statement of schema)client.exec(statement.replace('HASH_TYPE','BLOB'));
    return {
        async googleAccount(subject,sessionKey,expires){
            // Synchronous SQLite transaction, with no awaits holding its write lock.
            client.exec('BEGIN IMMEDIATE');
            try{
                let row=client.prepare('SELECT i.login FROM google_identities i JOIN users u ON u.login=i.login WHERE subject=?').get(subject);
                if(!row){
                    row=newGoogleAccount();
                    client.prepare('INSERT INTO users (login,salt,hash,data) VALUES (?,?,?,NULL)').run(row.login,row.salt,row.hash);
                    client.prepare('INSERT INTO google_identities (subject,login) VALUES (?,?)').run(subject,row.login);
                }
                client.prepare('INSERT INTO sessions (key,login,expires) VALUES (?,?,?)').run(sessionKey,row.login,expires);
                client.exec('COMMIT');
                return row.login;
            }catch(error){client.exec('ROLLBACK');throw error}
        },
        async get(sql,...args){return client.prepare(sql).get(...args)},
        async all(sql,...args){return client.prepare(sql).all(...args)},
        async run(sql,...args){return client.prepare(sql).run(...args)},
        async close(){client.close()}
    };
}
