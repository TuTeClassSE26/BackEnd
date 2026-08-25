pipeline {
    agent any

    options {
        // Không checkout tự động vì bên dưới đã có Checkout riêng
        skipDefaultCheckout(true)

        // Không cho 2 pipeline deploy cùng lúc
        disableConcurrentBuilds()

        // Tránh job treo vô hạn
        timeout(time: 20, unit: 'MINUTES')

        // Log có timestamp
        timestamps()

        // Không giữ log build vô hạn
        buildDiscarder(logRotator(numToKeepStr: '20'))
    }

    environment {
        APP_NAME = 'tuteclass-backend'

        TEST_IMAGE = "${APP_NAME}-test:${BUILD_NUMBER}"
        BUILD_IMAGE = "${APP_NAME}:${BUILD_NUMBER}"

        // Image đang được docker-compose sử dụng
        DEPLOY_IMAGE = "${APP_NAME}:develop"
    }

    stages {

        // =====================================
        // SOURCE
        // =====================================

        stage('Checkout') {
            steps {
                checkout scm

                sh '''
                    echo "Branch: ${BRANCH_NAME:-unknown}"
                    echo "Commit: $(git rev-parse --short HEAD)"
                '''
            }
        }

        // =====================================
        // CI
        // =====================================

        stage('Test') {
            steps {
                sh '''
                    set -e

                    docker build \
                        --target test \
                        -t ${TEST_IMAGE} \
                        .
                '''
            }
        }

        stage('Build Image') {
            steps {
                sh '''
                    set -e

                    docker build \
                        --target final \
                        -t ${BUILD_IMAGE} \
                        .
                '''
            }
        }

        stage('Validate Compose') {
            steps {
                sh '''
                    docker compose config -q
                '''
            }
        }

        // =====================================
        // CD
        // =====================================

        stage('Deploy') {

            // Chỉ develop mới tự động deploy
            when {
                branch 'develop'
            }

            steps {
                sh '''
                    set -e

                    echo "Saving current image for rollback..."

                    docker image inspect ${DEPLOY_IMAGE} \
                        --format '{{.Id}}' \
                        > .previous_image_id 2>/dev/null || true


                    echo "Promoting build ${BUILD_NUMBER}..."

                    docker tag \
                        ${BUILD_IMAGE} \
                        ${DEPLOY_IMAGE}


                    echo "Deploying application..."

                    docker compose up \
                        -d \
                        --no-build \
                        --force-recreate \
                        api
                '''
            }
        }

        stage('Health Check') {

            when {
                branch 'develop'
            }

            steps {
                sh '''
                    echo "Checking API health..."

                    for i in 1 2 3 4 5 6 7 8 9 10; do

                        if curl \
                            --fail \
                            --silent \
                            http://localhost:8080/api/health/ping > /dev/null
                        then
                            echo "API is healthy."
                            exit 0
                        fi

                        echo "Attempt ${i}/10 - API not ready."
                        sleep 5
                    done


                    echo "Health check failed."


                    # ==========================
                    # ROLLBACK
                    # ==========================

                    if [ -s .previous_image_id ]; then

                        PREVIOUS_IMAGE=$(cat .previous_image_id)

                        echo "Rolling back to ${PREVIOUS_IMAGE}"

                        docker tag \
                            ${PREVIOUS_IMAGE} \
                            ${DEPLOY_IMAGE}

                        docker compose up \
                            -d \
                            --no-build \
                            --force-recreate \
                            api

                        echo "Rollback completed."

                    else
                        echo "No previous image available."
                    fi


                    exit 1
                '''
            }
        }
    }

    // =========================================
    // POST BUILD
    // =========================================

    post {

        success {
            echo "CI/CD completed successfully."
        }

        failure {
            echo "CI/CD failed."

            sh '''
                docker compose logs \
                    --tail=100 \
                    api || true
            '''
        }

        always {
            sh '''
                docker image rm \
                    ${TEST_IMAGE} \
                    2>/dev/null || true

                docker image rm \
                    ${BUILD_IMAGE} \
                    2>/dev/null || true
            '''
        }
    }
}