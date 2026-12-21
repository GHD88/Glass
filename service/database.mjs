import {DatabaseSync} from 'node:sqlite';
import pg from 'pg';

const schema = [
    'CREATE TABLE IF NOT EXISTS users (login TEXT PRIMARY KEY, salt TEXT NOT NULL, hash HASH_TYPE NOT NULL, data TEXT)',
    'CREATE TABLE IF NOT EXISTS sessions (key TEXT PRIMARY KEY, login TEXT NOT NULL, expires BIGINT NOT NULL)',
    'CREATE TABLE IF NOT EXISTS vaults (login TEXT PRIMARY KEY, rev INTEGER NOT NULL, payload TEXT NOT NULL)',
    'CREATE INDEX IF NOT EXISTS sessions_expires ON sessions(expires)'
];

export async function makeDatabase({url, filename, postgresClient}){
    if(url || postgresClient){
        const client=postgresClient || new pg.Pool({connectionString:url,max:2});
        for(const statement of schema)await client.query(statement.replace('HASH_TYPE','BYTEA'));
        const query=(sql,args)=>{
            let count=0;
            return client.query(sql.replace(/\?/g,()=>'$'+(++count)),args);
        };
        return {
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
        async get(sql,...args){return client.prepare(sql).get(...args)},
        async all(sql,...args){return client.prepare(sql).all(...args)},
        async run(sql,...args){return client.prepare(sql).run(...args)},
        async close(){client.close()}
    };
}
